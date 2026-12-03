"""Runs complete examinations through the real API with artificial scans, and checks every mark independently.

Usage: omr-worker\\.venv\\Scripts\\python scripts\\demo_flow.py
Needs the API (demo data on) and the OMR worker to be running. Run it once on a fresh demo database.
"""
import pathlib
import random
import sys
import time
from decimal import Decimal

import httpx
import numpy as np

ROOT = pathlib.Path(__file__).parents[1]
sys.path.insert(0, str(ROOT / "omr-worker"))
import synth  # noqa: E402

BASE = sys.argv[1] if len(sys.argv) > 1 else "http://127.0.0.1:5100/api"
PW = "Demo@2026"
OUT = ROOT / "sample-data"
random.seed(11)
checks = 0


def check(ok, what):
    global checks
    checks += 1
    if not ok:
        raise SystemExit(f"CHECK FAILED: {what}")


class Api:
    def __init__(self, user):
        self.c = httpx.Client(base_url=BASE, timeout=300)
        r = self.c.post("/auth/login", json={"userName": user, "password": PW})
        check(r.status_code == 200, f"login {user}: {r.text}")
        self.c.headers["Authorization"] = "Bearer " + r.json()["accessToken"]

    def call(self, method, url, expect=None, **kw):
        r = self.c.request(method, url, **kw)
        if expect is not None:
            check(r.status_code == expect, f"{method} {url}: expected {expect}, got {r.status_code} {r.text[:300]}")
        elif r.status_code >= 400:
            raise SystemExit(f"{method} {url} -> {r.status_code} {r.text[:500]}")
        return r.json() if "json" in r.headers.get("content-type", "") else r.content

    def get(self, url, **kw):
        return self.call("GET", url, **kw)

    def post(self, url, body=None, **kw):
        return self.call("POST", url, json=body if body is not None else {}, **kw)

    def all(self, url):
        sep, page, out = "&" if "?" in url else "?", 1, []
        while True:
            d = self.get(f"{url}{sep}page={page}&pageSize=200")
            out += d["items"]
            if len(out) >= d["total"] or not d["items"]:
                return out
            page += 1


head, helper, teacher = Api("maulik"), Api("nitisha"), Api("phy.teacher")
years = head.all("/academic-years")
classes = {c["standard"]: c for c in head.all("/classes")}
types = {t["code"]: t for t in head.all("/exam-types")}
subjects = {s["code"]: s for s in head.all("/subjects")}
patterns = {p["examTypeCode"]: p for p in head.all("/exam-patterns")}
templates = {t["questionCount"]: t for t in head.get("/omr-templates/options")}
year = next(y for y in years if y["isCurrent"])["id"]


def base(name, kind, std, date, count, **kw):
    return dict(name=name, examTypeId=types[kind]["id"], academicYearId=year, classId=classes[std]["id"], examDate=date, startTime="09:00:00", medium="English", numberOfSets=4, shuffleQuestions=True, shuffleOptions=True,
                easyPercent=30, mediumPercent=50, hardPercent=20, multipleMarkPolicy="Negative", omrTemplateVersionId=templates[count]["versionId"], studentGroups="A,B,AB", durationMinutes=60, batchIds=[], subjects=[]) | kw


def custom(sub, n, pos=1, neg=0.25):
    return dict(subjectId=subjects[sub]["id"], questionCount=n, positiveMarks=pos, negativeMarks=neg, unansweredMarks=0, chapterIds=[])


def create(body):
    e = head.post("/exams", body, expect=201)
    warnings = head.post(f"/exams/{e['exam']['id']}/autofill?replace=true")["warnings"]
    for w in warnings:
        print("   note:", w)
    return e["exam"]["id"]


def lock(eid):
    head.post(f"/exams/{eid}/submit")
    helper.call("POST", f"/exams/{eid}/approve", expect=403)  # helper staff can never approve a paper
    head.post(f"/exams/{eid}/approve")
    head.post(f"/exams/{eid}/sets")
    check(all(head.get(f"/exams/{eid}/sets/verify").values()), "set fingerprints")
    helper.call("GET", f"/exams/{eid}/keys", expect=403)  # helper staff can never see answers
    head.post(f"/exams/{eid}/keys/1/approve")


def scan_exam(eid, label, seed, special=True):
    """Prints sheets, fills them in with known answers, scans them, and returns the truth per roll number."""
    helper.post(f"/exams/{eid}/sheets", {"preprinted": True, "assignSets": True})
    sheets = helper.all(f"/exams/{eid}/sheets?sort=rollNumber,sheetNo")
    pdf = helper.get(f"/exams/{eid}/sheets/pdf")
    ex = head.get(f"/exams/{eid}")
    layout = head.get(f"/omr-templates/versions/{ex['omrTemplateVersionId']}/layout")
    keys = {k["setCode"]: {l["position"]: l["correctOptions"] for l in k["lines"]} for k in head.get(f"/exams/{eid}/keys")}
    rng, total, pages = np.random.default_rng(seed), ex["exam"]["totalQuestions"], len(layout["pages"])
    import pymupdf
    check(pymupdf.open(stream=pdf, filetype="pdf").page_count == len(sheets) * pages, "one printed page per sheet page")
    truth, images, notes = {}, [], {}
    for i, sh in enumerate(sheets):
        ability, key, ans = rng.beta(5, 3.2), keys[sh["setCode"]], {}
        for n in range(1, total + 1):
            u = rng.random()
            if u < 0.07:
                ans[n] = ""
            elif u < 0.075:
                ans[n] = "".join(sorted(rng.choice(list("ABCD"), 2, replace=False)))
            else:
                ans[n] = key[n] if rng.random() < ability else str(rng.choice([o for o in "ABCD" if o != key[n]]))
        truth[sh["rollNumber"]] = (sh["setCode"], ans)
        for p in range(pages):
            img = synth.render(pdf, i * pages + p)
            synth.fill(img, layout["pages"][p], ans, rng, strength=float(rng.uniform(0.8, 1)), cover=float(rng.uniform(0.88, 1.03)))
            if special and i == 2 and p == 0:
                # One faint mark: it must be sent to a person, not guessed.
                q = layout["pages"][0]["questions"][0]
                clean = synth.render(pdf, i * pages)
                y0, y1 = int((q["y"] - 3) * synth.S), int((q["y"] + 3) * synth.S)
                x0, x1 = int((q["options"][0]["x"] - 3) * synth.S), int((q["options"][-1]["x"] + 3) * synth.S)
                img[y0:y1, x0:x1] = clean[y0:y1, x0:x1]
                synth.mark(img, q["options"][1], rng, strength=0.36)
                ans[q["no"]] = "B"
                notes["faint"] = (sh["rollNumber"], q["no"])
            images.append(synth.distort(img, rng, angle=float(rng.uniform(-2, 2)), noise=float(rng.uniform(0, 7)), blur=float(rng.uniform(0, 0.7)), shadow=float(rng.uniform(0, 0.2)), quarter=2 if rng.random() < 0.15 else 0))
    b = helper.post("/scanning/batches", {"examinationId": eid})
    step = 20
    for k in range(0, len(images), step):
        part = images[k:k + step]
        name, data = f"{label}-{k // step + 1}.pdf", synth.to_pdf(part)
        if k == 0:
            (OUT / "scans").mkdir(parents=True, exist_ok=True)
            (OUT / "scans" / name).write_bytes(data)
            first = (name, data)
        helper.call("POST", f"/scanning/batches/{b['id']}/files", files=[("uploads", (name, data, "application/pdf"))])
    if special:
        # The very same file again, and a fresh scan of one sheet that was already read.
        again = helper.call("POST", f"/scanning/batches/{b['id']}/files", files=[("uploads", first)])
        check(again[0]["status"] == "Duplicate", "the same file is not read twice")
        extra = synth.encode(synth.distort(images[0], rng, angle=1.0))
        helper.call("POST", f"/scanning/batches/{b['id']}/files", files=[("uploads", ("rescan.jpg", extra, "image/jpeg"))])
        helper.call("POST", f"/scanning/batches/{b['id']}/files", files=[("uploads", ("blank-paper.jpg", synth.encode(np.full((2300, 1650, 3), 250, np.uint8)), "image/jpeg"))])
        helper.call("POST", f"/scanning/batches/{b['id']}/files", files=[("uploads", ("fake.pdf", b"this is not a pdf at all", "application/pdf"))], expect=400)
    for _ in range(600):
        s = helper.get(f"/scanning/batches/{b['id']}")
        if s["filesPending"] == 0:
            break
        time.sleep(1)
    print(f"   {label}: {s['total']} pages read, {s['processed']} clean, {s['needsReview']} to review, {s['failed']} failed, {s['duplicate']} duplicate")
    check(s["filesFailed"] == 0, "no file failed")
    if special:
        check(s["duplicate"] == 1 and s["failed"] == 1, "duplicate and unreadable pages are recognised")
    return truth, b["id"], notes


def review(eid, truth, notes):
    """Helper proposes corrections; the Science Head approves them."""
    todo = helper.all(f"/scanning/results?f_examinationId={eid}&f_status=NeedsReview")
    for r in todo:
        d = helper.get(f"/scanning/results/{r['id']}")
        for a in d["responses"]:
            if a["needsReview"]:
                want = truth[r["rollNumber"]][1][a["questionNo"]]
                st = helper.post(f"/scanning/results/{r['id']}/corrections", {"field": f"Q{a['questionNo']}", "value": want, "reason": "Checked against the paper sheet"})
                check(st["status"] == "PendingApproval", "helper corrections wait for approval")
        for v in helper.get(f"/scanning/results/{r['id']}")["reviews"]:
            if v["status"] == "PendingApproval":
                helper.call("POST", f"/scanning/reviews/{v['id']}/approve", expect=403)
                head.post(f"/scanning/reviews/{v['id']}/approve")
        for x in head.get(f"/scanning/results/{r['id']}")["exceptions"]:
            if x["resolvedAt"] is None and x["type"] == "LowQuality":
                head.post(f"/scanning/exceptions/{x['id']}/accept", {"reason": "Readable"})
        check(head.get(f"/scanning/results/{r['id']}")["result"]["status"] == "Processed", f"review finished for {r['rollNumber']}")
    for r in helper.all(f"/scanning/results?f_examinationId={eid}&f_status=Failed"):
        helper.post(f"/scanning/results/{r['id']}/reject", {"reason": "Blank paper"})


def verify_marks(eid, truth):
    """Works the marks out again here, and compares them with the server's, student by student."""
    ex = head.get(f"/exams/{eid}")
    keys = {k["setCode"]: {l["position"]: l for l in k["lines"]} for k in head.get(f"/exams/{eid}/keys")}
    rules = {s["subjectName"]: s for s in ex["subjects"]}
    rows = head.all(f"/results/exams/{eid}")
    check(len(rows) == len(truth), f"every student has a result ({len(rows)} of {len(truth)})")
    totals = {}
    for r in rows:
        set_code, ans = truth[r["rollNumber"]]
        total, c = Decimal(0), dict(correct=0, incorrect=0, unanswered=0, multipleMarked=0)
        for n, marked in ans.items():
            line = keys[set_code][n]
            rule = rules[line["subjectName"]]
            pos, neg = Decimal(str(rule["positiveMarks"])), Decimal(str(rule["negativeMarks"]))
            if line["disposition"] == "Bonus":
                total += pos
            elif marked == "":
                c["unanswered"] += 1
            elif len(marked) > 1:
                c["multipleMarked"] += 1
                total -= neg
            elif marked in line["correctOptions"]:
                c["correct"] += 1
                total += pos
            else:
                c["incorrect"] += 1
                total -= neg
        check(r["setCode"] == set_code and Decimal(str(r["totalMarks"])) == total, f"marks of {r['rollNumber']}: server {r['totalMarks']}, expected {total}")
        check(all(r[k] == v for k, v in c.items()), f"counts of {r['rollNumber']}: {c}")
        totals[r["rollNumber"]] = total
    for r in rows:
        check(r["rank"] == 1 + sum(t > totals[r["rollNumber"]] for t in totals.values()), f"rank of {r['rollNumber']}")
    return totals


def finish(eid, truth, publish=True):
    r = head.get(f"/results/exams/{eid}/readiness")
    check(r["keysApproved"] and not r["problems"], f"ready: {r['problems']}")
    teacher.call("POST", f"/results/exams/{eid}/evaluate", json={}, expect=403)
    helper.call("GET", f"/results/exams/{eid}", expect=403)
    head.post(f"/results/exams/{eid}/evaluate")
    totals = verify_marks(eid, truth)
    head.call("POST", f"/results/exams/{eid}/publish", json={}, expect=409)  # must be verified first
    head.post(f"/results/exams/{eid}/verify", {"reason": "Checked"})
    if publish:
        head.post(f"/results/exams/{eid}/publish", {"reason": "Approved"})
    return totals


GJ, NT = patterns["GUJCET"]["id"], patterns["NEET"]["id"]
done = []
print("1. Weekly tests")
for n, (name, std, date, sub, cnt, tpl) in enumerate([("Weekly Test 1 – Physics", 12, "2026-10-10", "PHY", 20, 20), ("Weekly Test 2 – Chemistry", 12, "2026-10-24", "CHE", 40, 40), ("Weekly Test 3 – Physics", 12, "2026-11-07", "PHY", 20, 20), ("Weekly Test – Biology (Class 11)", 11, "2026-11-14", "BIO", 20, 20)]):
    eid = create(base(name, "WEEKLY", std, date, tpl, subjects=[custom(sub, cnt)], durationMinutes=30))
    lock(eid)
    truth, batch, notes = scan_exam(eid, f"weekly{n + 1}", 50 + n, special=n == 0)
    review(eid, truth, notes)
    finish(eid, truth)
    done.append((name, len(truth)))

print("2. GUJCET practice (three papers)")
for paper, groups, cnt, date in (("PC", "A,B,AB", 80, "2026-11-21"), ("M", "A,AB", 40, "2026-11-22"), ("B", "B,AB", 40, "2026-11-22")):
    eid = create(base(f"GUJCET Practice 1 – {paper}", "GUJCET", 12, date, cnt, patternVersionId=GJ, paperCode=paper, studentGroups=groups, seriesName="GUJCET Practice 1"))
    lock(eid)
    truth, batch, notes = scan_exam(eid, f"gujcet-{paper}", 70 + cnt + len(groups), special=paper == "PC")
    review(eid, truth, notes)
    totals = finish(eid, truth)
    done.append((f"GUJCET {paper}", len(truth)))
    if paper == "PC":
        pc = (eid, truth)
        ex = head.get(f"/exams/{eid}")
        (OUT / "papers").mkdir(parents=True, exist_ok=True)
        for s in ex["sets"][:2]:
            (OUT / "papers" / f"GUJCET-PC-set-{s['setCode']}.pdf").write_bytes(helper.get(f"/exams/{eid}/sets/{s['id']}/pdf?kind=Question"))
        helper.call("GET", f"/exams/{eid}/sets/{ex['sets'][0]['id']}/pdf?kind=AnswerKey", expect=403)
        (OUT / "papers" / "GUJCET-PC-set-A-solutions.pdf").write_bytes(head.get(f"/exams/{eid}/sets/{ex['sets'][0]['id']}/pdf?kind=Solution"))
        (OUT / "papers" / "GUJCET-PC-answer-key-A.pdf").write_bytes(head.get(f"/exams/{eid}/sets/{ex['sets'][0]['id']}/pdf?kind=AnswerKey"))
        (OUT / "papers" / "GUJCET-PC-ranklist.pdf").write_bytes(head.get(f"/results/exams/{eid}/ranklist"))

print("3. Answer key revision and controlled re-evaluation")
eid, truth = pc
before = {r["rollNumber"]: Decimal(str(r["totalMarks"])) for r in head.all(f"/results/exams/{eid}")}
lines = head.get(f"/exams/{eid}/keys")[0]["lines"]
bonus, change = lines[0], lines[1]
new = next(o for o in "ABCD" if o != change["originalOptions"])
v = head.post(f"/exams/{eid}/keys/revise", {"reason": "Demo: question 1 is a bonus, question 2 has a second correct option", "changes": [{"questionId": bonus["questionId"], "correctOptions": "", "disposition": "Bonus"}, {"questionId": change["questionId"], "correctOptions": change["originalOptions"] + new, "disposition": "Normal"}]})["version"]
head.post(f"/exams/{eid}/keys/{v}/approve")
check(head.get(f"/results/exams/{eid}/readiness")["newerKeyThanRun"], "the system asks for a new evaluation")
head.call("POST", f"/results/exams/{eid}/evaluate", json={}, expect=400)  # a reason is required
head.post(f"/results/exams/{eid}/evaluate", {"reason": "Answer key revised"})
student = Api("student120001")
mine = [r for r in student.all("/results/mine") if r["examinationId"] == eid]
check(Decimal(str(mine[0]["totalMarks"])) == before["120001"], "the student still sees the published marks until the new ones are published")
after = verify_marks(eid, truth)
check(all(after[k] >= before[k] for k in before) and any(after[k] > before[k] for k in before), "marks only rose")
head.post(f"/results/exams/{eid}/verify")
head.post(f"/results/exams/{eid}/publish")
runs = head.get(f"/results/exams/{eid}/runs")
check([r["status"] for r in runs] == ["Published", "Superseded"], f"both runs are kept: {[r['status'] for r in runs]}")
old = {r["rollNumber"]: Decimal(str(r["totalMarks"])) for r in head.all(f"/results/exams/{eid}?runId={runs[1]['id']}")}
check(old == before, "the first run's marks are unchanged")
card = student.get(f"/results/{[r for r in student.all('/results/mine') if r['examinationId'] == eid][0]['id']}/scorecard")
check(card[:5] == b"%PDF-", "scorecard")
(OUT / "papers" / "scorecard-120001.pdf").write_bytes(card)
other = next(r for r in head.all(f"/results/exams/{eid}") if r["rollNumber"] == "120002")
student.call("GET", f"/results/{other['id']}", expect=404)  # nobody can open another student's result
student.call("GET", "/students", expect=403)
student.call("GET", f"/exams/{eid}", expect=403)

print("4. NEET practice (two-page sheets)")
eid = create(base("NEET Practice 1", "NEET", 12, "2026-11-28", 180, patternVersionId=NT, paperCode="NEET", studentGroups="B,AB"))
lock(eid)
truth, batch, notes = scan_exam(eid, "neet", 91, special=False)
review(eid, truth, notes)
finish(eid, truth, publish=False)
done.append(("NEET", len(truth)))

print("5. Blank sheets with a bubbled roll number, left waiting in the scanning centre")
eid = create(base("Weekly Test 4 – Mathematics", "WEEKLY", 12, "2026-12-01", 20, subjects=[custom("MAT", 20)], studentGroups="A,AB", durationMinutes=30))
lock(eid)
helper.post(f"/exams/{eid}/sheets", {"preprinted": False, "blankCount": 8})
sheets = helper.all(f"/exams/{eid}/sheets?sort=rollNumber,sheetNo")
pdf = helper.get(f"/exams/{eid}/sheets/pdf?preprinted=false")
layout = head.get(f"/omr-templates/versions/{templates[20]['versionId']}/layout")
rng = np.random.default_rng(5)
imgs = []
for i, (roll, st) in enumerate([("120001", "A"), ("120002", "B"), ("120006", "C"), ("120007", "D"), ("129999", "A"), ("120011", None), ("120012", "Z"), ("120001", "B")]):
    img = synth.render(pdf, i)
    synth.fill(img, layout["pages"][0], {n: str(rng.choice(list("ABCD"))) for n in range(1, 21)}, rng, roll, st)
    imgs.append(synth.distort(img, rng, angle=1))
b = helper.post("/scanning/batches", {"examinationId": eid})
helper.call("POST", f"/scanning/batches/{b['id']}/files", files=[("uploads", ("blank-sheets.tiff", synth.to_tiff(imgs), "image/tiff"))])
for _ in range(120):
    s = helper.get(f"/scanning/batches/{b['id']}")
    if s["filesPending"] == 0:
        break
    time.sleep(1)
res = helper.all(f"/scanning/results?f_scanBatchId={b['id']}&sort=filePageNo")
got = [(r["status"], r["rollNumber"], r["setCode"]) for r in res]
print("  ", got)
check([g[0] for g in got[:4]] == ["Processed"] * 4 and [g[1] for g in got[:4]] == ["120001", "120002", "120006", "120007"] and [g[2] for g in got[:4]] == list("ABCD"), "blank sheets are matched by roll number")
check(all(g[0] == "NeedsReview" for g in got[4:]), "unknown roll, no set, wrong set and a second sheet for one student all go to a person")
head.call("POST", f"/results/exams/{eid}/evaluate", json={}, expect=409)  # unresolved sheets block evaluation

print("6. Upcoming examinations")
create(base("Weekly Test 5 – Physics", "WEEKLY", 11, "2026-12-12", 40, subjects=[custom("PHY", 40)], durationMinutes=45))
eid = create(base("Weekly Test 6 – PCM", "WEEKLY", 12, "2026-12-19", 80, subjects=[custom("PHY", 25), custom("CHE", 25), custom("MAT", 25)], studentGroups="A,AB", durationMinutes=90))
head.post(f"/exams/{eid}/submit")
eid = create(base("GUJCET Practice 2 – PC", "GUJCET", 12, "2027-01-09", 80, patternVersionId=GJ, paperCode="PC", seriesName="GUJCET Practice 2"))
lock(eid)
g = base("ભૌતિક વિજ્ઞાન સાપ્તાહિક કસોટી", "WEEKLY", 12, "2026-12-26", 20, subjects=[custom("PHY", 20)], medium="Gujarati", durationMinutes=30)
eid = create(g)
lock(eid)
ex = head.get(f"/exams/{eid}")
(OUT / "papers" / "Gujarati-physics-set-B.pdf").write_bytes(helper.get(f"/exams/{eid}/sets/{ex['sets'][1]['id']}/pdf?kind=Question"))

print(f"\nALL {checks} CHECKS PASSED. Students marked: " + ", ".join(f"{n} {c}" for n, c in done))
