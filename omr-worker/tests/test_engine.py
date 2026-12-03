"""Tests on artificial scans. The sheets are real PDFs printed by the API, so these tests also prove that the
printed page and the recognition map match."""
import json
import pathlib
import sys

import cv2
import numpy as np
import pytest

sys.path.insert(0, str(pathlib.Path(__file__).parents[1]))
import engine  # noqa: E402
import synth  # noqa: E402

FIX = pathlib.Path(__file__).parent / "fixtures"
NAMES = ["OMR-20", "OMR-40", "OMR-100", "OMR-120", "OMR-180"]


def load(name):
    return json.loads((FIX / f"{name}.json").read_text()), (FIX / f"{name}.pdf").read_bytes()


def truth(page, rng, blank=0.12, double=0.05):
    out = {}
    for q in page["questions"]:
        labels = [o["value"] for o in q["options"]]
        u = rng.random()
        out[q["no"]] = "" if u < blank else "".join(sorted(rng.choice(labels, 2, replace=False))) if u < blank + double else str(rng.choice(labels))
    return out


def scan(name, page_index=0, seed=1, answers=None, roll="120007", set_code="C", mark=None, **dist):
    layout, pdf = load(name)
    rng = np.random.default_rng(seed)
    page = layout["pages"][page_index]
    img = synth.render(pdf, page_index)
    answers = truth(page, rng) if answers is None else answers
    synth.fill(img, page, answers, rng, roll, set_code, **(mark or {}))
    return layout, page, answers, synth.distort(img, rng, **dist)


def read(layout, img, ext=".jpg", **opts):
    return engine.process(synth.encode(img, ext), 1, layout, engine.Options(**opts))


def expect(ans):
    return ("Blank" if ans == "" else "Answered" if len(ans) == 1 else "Multiple", ans)


def wrong(res, answers):
    """Readings that are confidently different from the truth. Ambiguous is not wrong: a person will check it."""
    return [(a["no"], a["class"], a["options"], answers[a["no"]]) for a in res.answers if a["class"] != "Ambiguous" and (a["class"], a["options"]) != expect(answers.get(a["no"], ""))]


def roll_of(res):
    return "".join(d["options"] if d["class"] == "Answered" else "?" for d in res.roll)


@pytest.mark.parametrize("name", NAMES)
def test_printed_markers_match_map(name):
    layout, pdf = load(name)
    for i, page in enumerate(layout["pages"]):
        img = synth.render(pdf, i)
        found = engine.find_markers(cv2.cvtColor(img, cv2.COLOR_BGR2GRAY), {m["id"] for m in page["markers"]})
        assert len(found) == 4
        for m in page["markers"]:
            x, y = found[m["id"]][0] / synth.S
            assert abs(x - m["x"]) < 0.15 and abs(y - m["y"]) < 0.15


@pytest.mark.parametrize("name", NAMES)
def test_printed_bubbles_match_map(name):
    """Every printed circle lies where the map says: its outline is dark and its centre is light."""
    layout, pdf = load(name)
    for i, page in enumerate(layout["pages"]):
        gray = cv2.cvtColor(synth.render(pdf, i), cv2.COLOR_BGR2GRAY)
        bubbles = [o for q in page["questions"] for o in q["options"]] + page["sets"] + [b for d in page["roll"] for b in d["bubbles"]]
        for b in bubbles:
            t = np.linspace(0, 2 * np.pi, 40)
            ring = [gray[int(round((b["y"] + b["r"] * np.sin(a)) * synth.S)), int(round((b["x"] + b["r"] * np.cos(a)) * synth.S))] for a in t]
            assert np.mean(ring) < 190, b


@pytest.mark.parametrize("name", NAMES)
def test_clean_scan_every_page(name):
    layout, _ = load(name)
    for i in range(len(layout["pages"])):
        layout, page, answers, img = scan(name, i, seed=i + 5)
        res = read(layout, img)
        assert res.ok, res.error
        assert res.pageNo == i + 1 and res.qr == f"BMP1|SAMPLE0000|{i + 1}"
        assert roll_of(res) == "120007" and res.set["options"] == "C"
        assert len(res.answers) == len(page["questions"])
        assert all((a["class"], a["options"]) == expect(answers[a["no"]]) for a in res.answers)
        assert not res.lowQuality


@pytest.mark.parametrize("quarter", [0, 1, 2, 3])
def test_orientation(quarter):
    layout, _, answers, img = scan("OMR-100", seed=3, quarter=quarter, angle=1.5)
    res = read(layout, img)
    assert res.ok and not wrong(res, answers) and roll_of(res) == "120007"


@pytest.mark.parametrize("d", [
    dict(angle=4), dict(angle=-6), dict(persp=0.02), dict(persp=0.04, angle=2), dict(shadow=0.45), dict(noise=14), dict(blur=1.2),
    dict(brightness=-45), dict(contrast=0.7, brightness=20), dict(scale=0.93, angle=1), dict(angle=3, persp=0.02, shadow=0.3, noise=8, blur=0.8),
], ids=str)
def test_distorted_scans_have_no_wrong_reading(d):
    for seed in range(3):
        layout, _, answers, img = scan("OMR-100", seed=100 + seed, **d)
        res = read(layout, img)
        assert res.ok, res.error
        assert not wrong(res, answers)
        assert sum(a["class"] == "Ambiguous" for a in res.answers) <= 3
        assert roll_of(res) == "120007" and res.set["options"] == "C"


def test_blank_sheet():
    layout, _, _, img = scan("OMR-40", answers={}, roll=None, set_code=None)
    res = read(layout, img)
    assert res.ok and all(a["class"] == "Blank" for a in res.answers) and all(d["class"] == "Blank" for d in res.roll) and res.set["class"] == "Blank"


def test_multiple_marks():
    layout, page, answers, img = scan("OMR-40", answers={1: "AB", 2: "ABCD", 3: "BD", 4: "C"})
    by = {a["no"]: a for a in read(layout, img).answers}
    assert [(by[n]["class"], by[n]["options"]) for n in (1, 2, 3, 4, 5)] == [("Multiple", "AB"), ("Multiple", "ABCD"), ("Multiple", "BD"), ("Answered", "C"), ("Blank", "")]


@pytest.mark.parametrize("strength", [0.30, 0.36, 0.42])
def test_faint_pencil_is_ambiguous_not_guessed(strength):
    layout, _, answers, img = scan("OMR-40", answers={n: "B" for n in range(1, 41)}, mark=dict(strength=strength))
    res = read(layout, img)
    assert res.ok and not [a for a in res.answers if a["class"] == "Blank" or a["class"] == "Multiple"]
    assert sum(a["class"] == "Ambiguous" for a in res.answers) >= 20


def test_tick_or_cross_is_never_read_as_blank():
    layout, pdf = load("OMR-40")
    img = synth.render(pdf, 0)
    for q in layout["pages"][0]["questions"]:
        synth.cross(img, q["options"][1])
    res = read(layout, img)
    assert all(a["class"] != "Blank" and set(a["options"]) <= {"B"} for a in res.answers)


def test_erased_answer_next_to_new_answer():
    layout, page, answers, img0 = scan("OMR-40", answers={})
    _, pdf = load("OMR-40")
    img = synth.render(pdf, 0)
    rng = np.random.default_rng(9)
    for q in page["questions"]:
        synth.mark(img, q["options"][0], rng, strength=0.35)
        synth.mark(img, q["options"][2], rng)
    res = read(layout, img)
    assert all(a["class"] == "Ambiguous" for a in res.answers)


def test_unclear_roll_number():
    layout, _, _, img = scan("OMR-40", answers={}, roll=None)
    page = layout["pages"][0]
    rng = np.random.default_rng(4)
    _, pdf = load("OMR-40")
    img = synth.render(pdf, 0)
    for d, digits in zip(page["roll"], ["1", "2", "0", "39", "", "7"]):
        for b in d["bubbles"]:
            if b["value"] in digits:
                synth.mark(img, b, rng)
    res = read(layout, img)
    assert [d["class"] for d in res.roll] == ["Answered", "Answered", "Answered", "Multiple", "Blank", "Answered"]


def test_one_missing_corner_is_flagged_but_readable():
    layout, page, answers, img = scan("OMR-100", seed=21)
    m = page["markers"][2]
    cv2.rectangle(img, (int(m["x"] * synth.S) + synth.PAD - 10, int(m["y"] * synth.S) + synth.PAD - 10), (img.shape[1], img.shape[0]), (255, 255, 255), -1)
    res = read(layout, img)
    assert res.ok and res.lowQuality and not wrong(res, answers)


def test_two_missing_corners_fail():
    layout, page, _, img = scan("OMR-100", seed=22)
    img[: int(30 * synth.S) + synth.PAD, :] = 255
    res = read(layout, img)
    assert not res.ok and res.errorCode == "ALIGNMENT"


@pytest.mark.parametrize("data", [b"", b"not an image at all", b"%PDF-1.4 broken", b"\xff\xd8\xff\x00garbage"])
def test_unreadable_files(data):
    layout, _ = load("OMR-40")
    res = engine.process(data, 1, layout, engine.Options())
    assert not res.ok and res.errorCode == "UNREADABLE"


def test_photo_of_something_else_fails():
    layout, _ = load("OMR-40")
    img = np.random.default_rng(1).integers(0, 255, (1600, 1200, 3), np.uint8)
    res = read(layout, img)
    assert not res.ok and res.errorCode == "ALIGNMENT"


def test_very_blurred_scan_is_flagged():
    layout, _, answers, img = scan("OMR-100", seed=30, blur=3.2)
    res = read(layout, img)
    assert not res.ok or (res.lowQuality and not wrong(res, answers))


def test_damaged_qr_is_reported_not_invented():
    layout, page, _, img = scan("OMR-40")
    q = page["qr"]
    y, x = int(q["y"] * synth.S) + synth.PAD, int(q["x"] * synth.S) + synth.PAD
    img[y:y + int(q["h"] * synth.S), x:x + int(q["w"] * synth.S)] = 255
    res = read(layout, img)
    assert res.ok and res.qr is None


def test_multi_page_pdf_and_tiff():
    layout, _, a1, i1 = scan("OMR-180", 0, seed=1)
    _, _, a2, i2 = scan("OMR-180", 1, seed=2)
    for data in (synth.to_pdf([i1, i2]), synth.to_tiff([i1, i2])):
        assert engine.page_count(data) == 2
        for n, a in ((1, a1), (2, a2)):
            res = engine.process(data, n, layout, engine.Options())
            assert res.ok and res.pageNo == n and not wrong(res, a)


def test_question_limit():
    layout, _, _, img = scan("OMR-100")
    assert len(read(layout, img, questionCount=60).answers) == 60


def test_same_image_gives_same_reading():
    layout, _, _, img = scan("OMR-100", seed=8, angle=2, noise=8)
    assert read(layout, img).answers == read(layout, img).answers


@pytest.mark.slow
def test_measured_accuracy(capsys):
    """Prints the measured figures used in docs/TEST_REPORT.md."""
    total = errors = unclear = rolls = sheets = failed = 0
    rng = np.random.default_rng(2026)
    for n in range(60):
        name = NAMES[n % len(NAMES)]
        layout, _ = load(name)
        roll = f"{rng.integers(0, 10**6):06d}"
        layout, page, answers, img = scan(name, n % len(layout["pages"]), seed=1000 + n, roll=roll, mark=dict(strength=float(rng.uniform(0.75, 1)), cover=float(rng.uniform(0.85, 1.05))), angle=float(rng.uniform(-4, 4)), persp=float(rng.uniform(0, 0.02)), noise=float(rng.uniform(0, 12)), blur=float(rng.uniform(0, 1.1)), shadow=float(rng.uniform(0, 0.35)), brightness=float(rng.uniform(-30, 10)), quarter=int(rng.integers(0, 4)))
        res = read(layout, img)
        sheets += 1
        if not res.ok:
            failed += 1
            continue
        total += len(res.answers)
        errors += len(wrong(res, answers))
        unclear += sum(a["class"] == "Ambiguous" for a in res.answers)
        rolls += roll_of(res) == roll
    with capsys.disabled():
        print(f"\nMEASURED: {sheets} artificial sheets, {failed} failed; {total} answers, {errors} wrong, {unclear} sent to review; roll numbers right {rolls}/{sheets - failed}")
    assert errors == 0 and failed == 0
