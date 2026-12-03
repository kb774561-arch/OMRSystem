"""Makes filled OMR sheets (one PDF to upload) for the GUJCET PCM batch, so the scanning can be tried without a scanner.

Run it after the exam is locked, its answer key is approved and its OMR sheets are made:
    omr-worker\\.venv\\Scripts\\python scripts\\make_filled_sheets.py [exam code]
Without a code it uses the newest PCM exam. Demo use only.
"""
import json
import pathlib
import sys

import httpx
import numpy as np

ROOT = pathlib.Path(__file__).parents[1]
sys.path.insert(0, str(ROOT / "omr-worker"))
import synth  # noqa: E402

# (right, wrong) out of 120; the rest is left blank. Marks = right - wrong x 0.25
PLAN_FILE = ROOT / "sample-data" / "upload" / "plan.json"  # {"Student Name": [right, wrong]}; not kept in Git
PLAN = json.loads(PLAN_FILE.read_text(encoding="utf-8")) if PLAN_FILE.exists() else {}

c = httpx.Client(base_url="http://127.0.0.1:5100/api", timeout=120)
r = c.post("/auth/login", json={"userName": "maulik", "password": "Demo@2026"})
r.raise_for_status()
c.headers["Authorization"] = "Bearer " + r.json()["accessToken"]


def get(u):
    r = c.get(u)
    if r.status_code >= 400:
        raise SystemExit(r.json().get("message", r.text))
    return r.json() if "json" in r.headers["content-type"] else r.content


exams = get("/exams?pageSize=100&sort=-code")["items"]
if len(sys.argv) > 1:
    found = [e for e in exams if e["code"] == sys.argv[1]]
else:
    found = [e for e in exams if e["totalQuestions"] == 120 and e["examTypeCode"] == "GUJCET" and e["status"] in ("Locked", "Scanning")]
if not found:
    raise SystemExit("No locked 120-question GUJCET exam was found. Finish steps 1 to 4 first.")
d = get(f"/exams/{found[0]['id']}")
eid = d["exam"]["id"]
sheets = [s for s in get(f"/exams/{eid}/sheets?pageSize=200&sort=rollNumber,sheetNo")["items"] if s["status"] != "Void" and s["isPreprinted"]]
if not sheets:
    raise SystemExit("Make the OMR sheets first (exam > OMR sheets > Make sheets).")
layout = get(f"/omr-templates/versions/{d['omrTemplateVersionId']}/layout")
keys = {k["setCode"]: {x["position"]: x["correctOptions"] for x in k["lines"]} for k in get(f"/exams/{eid}/keys")}
pdf = get(f"/exams/{eid}/sheets/pdf?preprinted=true")
rng, images, total = np.random.default_rng(7), [], d["exam"]["totalQuestions"]
for i, s in enumerate(sheets):
    right, wrong = PLAN.get(s["studentName"], (total // 2, total // 4))
    right, wrong = min(right, total), min(wrong, total - min(right, total))
    set_code = s["setCode"] or "A"
    key, order = keys[set_code], list(rng.permutation(np.arange(1, total + 1)))
    ans = {int(n): key[int(n)][0] for n in order[:right]}
    ans |= {int(n): str(rng.choice([o for o in "ABCD" if o not in key[int(n)]])) for n in order[right:right + wrong]}
    for p, page in enumerate(layout["pages"]):
        img = synth.render(pdf, i * len(layout["pages"]) + p)
        synth.fill(img, page, ans, rng, None, None if s["setCode"] else set_code, strength=0.95)
        images.append(synth.distort(img, rng, angle=float(rng.uniform(-1.5, 1.5)), noise=4))
    print(f"{s['rollNumber']}  {s['studentName']:<22} set {set_code}  right {right}, wrong {wrong}, blank {total - right - wrong}  ->  {right - wrong * 0.25:g} marks")
out = ROOT / "sample-data" / "upload"
out.mkdir(parents=True, exist_ok=True)
f = out / f"{d['exam']['code']}-filled.pdf"
f.write_bytes(synth.to_pdf(images))
print("Upload this file:", f)
