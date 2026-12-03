"""OMR recognition engine.

Reads one scanned page. All positions come from the layout map that the PDF was
printed from, in millimetres. Nothing is guessed: a mark that is not clearly
filled or clearly empty is reported as Ambiguous.
"""
from __future__ import annotations

import base64
import json
from dataclasses import dataclass, field

import cv2
import numpy as np
import pymupdf
import zxingcpp

PX_PER_MM = 8.0          # about 203 DPI, used for the straightened page
PDF_DPI = 200
MAX_PIXELS = 60_000_000  # refuses absurdly large images


class PageError(Exception):
    def __init__(self, code: str, message: str):
        super().__init__(message)
        self.code = code


# ---------------------------------------------------------------- loading
def is_pdf(data: bytes) -> bool:
    return b"%PDF-" in data[:1024]


def is_tiff(data: bytes) -> bool:
    return data[:4] in (b"II*\0", b"MM\0*")


def page_count(data: bytes) -> int:
    if is_pdf(data):
        with pymupdf.open(stream=data, filetype="pdf") as doc:
            if doc.needs_pass:
                raise PageError("UNREADABLE", "The PDF is protected by a password.")
            return doc.page_count
    if is_tiff(data):
        ok, pages = cv2.imdecodemulti(np.frombuffer(data, np.uint8), cv2.IMREAD_COLOR)
        if not ok or not pages:
            raise PageError("UNREADABLE", "The TIFF file could not be read.")
        return len(pages)
    load_page(data, 1)
    return 1


def load_page(data: bytes, page: int) -> np.ndarray:
    img = None
    if is_pdf(data):
        with pymupdf.open(stream=data, filetype="pdf") as doc:
            if doc.needs_pass:
                raise PageError("UNREADABLE", "The PDF is protected by a password.")
            p = doc[page - 1]
            dpi = min(PDF_DPI, int((MAX_PIXELS / max(1.0, p.rect.width * p.rect.height)) ** 0.5 * 72))
            pix = p.get_pixmap(dpi=dpi, alpha=False)
            img = np.frombuffer(pix.samples, np.uint8).reshape(pix.height, pix.width, pix.n)
            img = cv2.cvtColor(img, cv2.COLOR_RGB2BGR if pix.n == 3 else cv2.COLOR_GRAY2BGR)
    elif is_tiff(data):
        ok, pages = cv2.imdecodemulti(np.frombuffer(data, np.uint8), cv2.IMREAD_COLOR)
        img = pages[page - 1] if ok and len(pages) >= page else None
    else:
        img = cv2.imdecode(np.frombuffer(data, np.uint8), cv2.IMREAD_COLOR)
    if img is None:
        raise PageError("UNREADABLE", "The image could not be read.")
    if img.shape[0] * img.shape[1] > MAX_PIXELS:
        raise PageError("UNREADABLE", "The image is too large.")
    return img


# ---------------------------------------------------------------- alignment
def _detector(strict: bool) -> cv2.aruco.ArucoDetector:
    p = cv2.aruco.DetectorParameters()
    p.cornerRefinementMethod = cv2.aruco.CORNER_REFINE_SUBPIX
    p.adaptiveThreshWinSizeMin, p.adaptiveThreshWinSizeMax, p.adaptiveThreshWinSizeStep = (5, 35, 10) if strict else (3, 75, 8)
    p.minMarkerPerimeterRate = 0.02
    if not strict:
        p.errorCorrectionRate = 0.8
    return cv2.aruco.ArucoDetector(cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_4X4_50), p)


def find_markers(gray: np.ndarray, ids: set[int]) -> dict[int, np.ndarray]:
    best: dict[int, np.ndarray] = {}
    for strict, src in ((True, gray), (False, gray), (False, cv2.medianBlur(gray, 3)), (False, cv2.createCLAHE(3.0, (8, 8)).apply(gray))):
        corners, found, _ = _detector(strict).detectMarkers(src)
        if found is None:
            continue
        seen: dict[int, np.ndarray] = {}
        for c, i in zip(corners, np.asarray(found).flatten()):
            if int(i) in ids:
                area = cv2.contourArea(c.reshape(4, 2))
                if int(i) not in seen or area > cv2.contourArea(seen[int(i)]):
                    seen[int(i)] = c.reshape(4, 2)
        if len(seen) > len(best):
            best = seen
        if len(best) >= 4:
            break
    return best


def pick_page(markers: dict[int, np.ndarray], layout: dict) -> tuple[dict, dict[int, np.ndarray]]:
    """Every page has its own four marker numbers. The page with the most markers wins."""
    options = []
    for pg in layout["pages"]:
        ids = {m["id"] for m in pg["markers"]}
        options.append((pg, {k: v for k, v in markers.items() if k in ids}))
    return max(options, key=lambda o: len(o[1]))


def straighten(img: np.ndarray, pg: dict, markers: dict[int, np.ndarray], layout: dict, log: list[str]) -> tuple[np.ndarray, int]:
    if len(markers) < 3:
        raise PageError("ALIGNMENT", f"Only {len(markers)} of 4 corner markers were found. Scan the whole page flat and clean.")
    src, dst = [], []
    for m in pg["markers"]:
        if m["id"] not in markers:
            continue
        x, y, s = m["x"], m["y"], m["size"]
        dst += [(x, y), (x + s, y), (x + s, y + s), (x, y + s)]
        src += markers[m["id"]].tolist()
    src_a, dst_a = np.float64(src), np.float64(dst) * PX_PER_MM
    # With three markers a full perspective fit can bend the missing corner, so a safer fit is used.
    if len(markers) == 4:
        H, _ = cv2.findHomography(src_a, dst_a, cv2.RANSAC, 6.0)
    else:
        A, _ = cv2.estimateAffine2D(src_a, dst_a, method=cv2.RANSAC, ransacReprojThreshold=6.0)
        H = None if A is None else np.vstack([A, [0, 0, 1]])
    if H is None or not np.isfinite(H).all():
        raise PageError("ALIGNMENT", "The corner markers do not form a page.")
    pts = cv2.perspectiveTransform(src_a.reshape(-1, 1, 2), H).reshape(-1, 2)
    err = float(np.sqrt(((pts - dst_a) ** 2).sum(1)).mean() / PX_PER_MM)
    log.append(f"alignment error {err:.3f} mm with {len(markers)} markers")
    if err > 0.8:
        raise PageError("ALIGNMENT", f"The page shape does not match the template (error {err:.2f} mm). It may be a photocopy at the wrong size or a folded sheet.")
    edge = H @ np.array([1, 0, 0]) - H @ np.array([0, 0, 0])
    rot = int(round(np.degrees(np.arctan2(edge[1], edge[0])) / 90.0) * 90) % 360
    size = (int(round(layout["width"] * PX_PER_MM)), int(round(layout["height"] * PX_PER_MM)))
    out = cv2.warpPerspective(img, H, size, flags=cv2.INTER_AREA if np.linalg.det(H[:2, :2]) < 1 else cv2.INTER_LINEAR, borderValue=(255, 255, 255))
    return out, rot


# ---------------------------------------------------------------- shading and marks
def flatten(gray: np.ndarray) -> np.ndarray:
    """Removes shadows and uneven light. Result: 0 = paper, 1 = black ink."""
    g = gray.astype(np.float32)
    k = int(7 * PX_PER_MM) | 1
    small = cv2.resize(gray, None, fx=0.25, fy=0.25, interpolation=cv2.INTER_AREA)
    kk = max(5, (k // 4) | 1)
    bg = cv2.morphologyEx(small, cv2.MORPH_CLOSE, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (kk, kk)))
    bg = cv2.GaussianBlur(bg, (kk, kk), 0)
    bg = cv2.resize(bg, (gray.shape[1], gray.shape[0]), interpolation=cv2.INTER_LINEAR).astype(np.float32)
    ink = 1.0 - g / np.maximum(bg, 20.0)
    ink = np.clip(ink, 0, 1)
    # The printed corner markers are true black. They set the scale for faint scans.
    return ink


def black_level(ink: np.ndarray, pg: dict) -> float:
    vals = []
    for m in pg["markers"]:
        u = m["size"] / 6
        x0, y0, w = (m["x"] + 0.25 * u) * PX_PER_MM, (m["y"] + 0.25 * u) * PX_PER_MM, 0.5 * u * PX_PER_MM
        patch = ink[int(y0):int(y0 + w) + 1, int(x0):int(x0 + m["size"] * PX_PER_MM * 0.9)]
        if patch.size:
            vals.append(float(np.median(patch)))
    return float(np.median(vals)) if vals else 1.0


def disc_mask(r: float) -> tuple[np.ndarray, int]:
    n = int(np.ceil(r))
    y, x = np.mgrid[-n:n + 1, -n:n + 1]
    return (x * x + y * y <= r * r), n


def ring_kernel(r: float, w: float = 1.3) -> tuple[np.ndarray, int]:
    n = int(np.ceil(r + 2 * w))
    y, x = np.mgrid[-n:n + 1, -n:n + 1]
    d = np.abs(np.sqrt(x * x + y * y) - r)
    k = np.exp(-(d / w) ** 2)
    return (k / k.sum()).astype(np.float32), n


def block_offset(ink: np.ndarray, bubbles: list[dict], reach_mm: float = 0.9) -> tuple[float, float]:
    """Paper stretches and curls a little. Finds the small shift that puts the printed circles under the map."""
    if not bubbles:
        return 0.0, 0.0
    r = bubbles[0]["r"] * PX_PER_MM
    k, n = ring_kernel(r)
    reach = int(round(reach_mm * PX_PER_MM))
    acc = np.zeros((2 * reach + 1, 2 * reach + 1), np.float32)
    used = 0
    for b in bubbles:
        cx, cy = int(round(b["x"] * PX_PER_MM)), int(round(b["y"] * PX_PER_MM))
        y0, y1, x0, x1 = cy - n - reach, cy + n + reach + 1, cx - n - reach, cx + n + reach + 1
        if y0 < 0 or x0 < 0 or y1 > ink.shape[0] or x1 > ink.shape[1]:
            continue
        # Clipping keeps a heavy pen mark from outvoting the thin printed circles.
        acc += cv2.matchTemplate(np.minimum(ink[y0:y1, x0:x1], 0.6), k, cv2.TM_CCORR)
        used += 1
    if not used:
        return 0.0, 0.0
    yy, xx = np.mgrid[-reach:reach + 1, -reach:reach + 1]
    score = acc / used - 0.0006 * np.sqrt(xx * xx + yy * yy)  # prefers no shift when the evidence is weak
    iy, ix = np.unravel_index(int(score.argmax()), score.shape)
    if score[iy, ix] - score[reach, reach] < 0.004:
        return 0.0, 0.0
    return float(ix - reach), float(iy - reach)


def fill_of(ink: np.ndarray, x: float, y: float, r: float, black: float) -> float:
    """Average darkness inside the bubble (80% of its radius, so the printed outline is left out)."""
    mask, n = disc_mask(max(2.0, r * 0.80))
    cx, cy = int(round(x)), int(round(y))
    y0, y1, x0, x1 = cy - n, cy + n + 1, cx - n, cx + n + 1
    if y0 < 0 or x0 < 0 or y1 > ink.shape[0] or x1 > ink.shape[1]:
        return 0.0
    v = float(ink[y0:y1, x0:x1][mask].mean())
    return min(1.0, v / max(0.35, black))


@dataclass
class Options:
    fillThreshold: float = 0.45
    blankThreshold: float = 0.25
    minConfidence: float = 0.60
    questionCount: int = 0

    @staticmethod
    def parse(s: str) -> "Options":
        d = json.loads(s)
        return Options(**{k: d[k] for k in ("fillThreshold", "blankThreshold", "minConfidence", "questionCount") if k in d})


def classify(fills: list[float], labels: list[str], o: Options) -> tuple[str, str, float]:
    """Answered: one filled, all others empty. Blank: all empty. Multiple: two or more filled, the rest empty. Anything else: Ambiguous."""
    filled = [i for i, f in enumerate(fills) if f >= o.fillThreshold]
    grey = [i for i, f in enumerate(fills) if o.blankThreshold < f < o.fillThreshold]
    gap = max(0.05, o.fillThreshold - o.blankThreshold)

    def margin(f: float) -> float:
        # 1.0 = far from the line between empty and filled, 0 = exactly on it
        mid = (o.fillThreshold + o.blankThreshold) / 2
        return min(1.0, abs(f - mid) / gap)

    conf = min(margin(f) for f in fills)
    text = "".join(labels[i] for i in filled)
    if grey:
        return "Ambiguous", text, round(min(conf, 0.49), 4)
    if not filled:
        return "Blank", "", round(conf, 4)
    if len(filled) == 1:
        # A second bubble that is clearly darker than an untouched one may be an erased answer.
        rest = sorted((f for i, f in enumerate(fills) if i != filled[0]), reverse=True)
        if rest and rest[0] > 0.6 * fills[filled[0]]:
            return "Ambiguous", text, 0.4
        return "Answered", text, round(conf, 4)
    return "Multiple", text, round(conf, 4)


# ---------------------------------------------------------------- page
@dataclass
class Result:
    ok: bool = False
    errorCode: str | None = None
    error: str | None = None
    log: list[str] = field(default_factory=list)
    quality: dict | None = None
    lowQuality: bool = False
    qr: str | None = None
    pageNo: int | None = None
    rotation: int = 0
    confidence: float = 0.0
    pxPerMm: float = PX_PER_MM
    roll: list | None = None
    set: dict | None = None
    answers: list | None = None
    normalizedJpeg: str | None = None
    originalJpeg: str | None = None


def jpeg(img: np.ndarray, quality: int, max_side: int = 2400) -> str:
    s = max_side / max(img.shape[:2])
    if s < 1:
        img = cv2.resize(img, None, fx=s, fy=s, interpolation=cv2.INTER_AREA)
    return base64.b64encode(cv2.imencode(".jpg", img, [cv2.IMWRITE_JPEG_QUALITY, quality])[1]).decode()


def read_qr(page: np.ndarray, box: dict, original: np.ndarray) -> str | None:
    pad = 4
    y0, y1 = max(0, int((box["y"] - pad) * PX_PER_MM)), int((box["y"] + box["h"] + pad) * PX_PER_MM)
    x0, x1 = max(0, int((box["x"] - pad) * PX_PER_MM)), int((box["x"] + box["w"] + pad) * PX_PER_MM)
    crop = cv2.cvtColor(page[y0:y1, x0:x1], cv2.COLOR_BGR2GRAY)
    tries = [crop, cv2.resize(crop, None, fx=2, fy=2, interpolation=cv2.INTER_CUBIC), cv2.GaussianBlur(crop, (3, 3), 0),
             cv2.threshold(crop, 0, 255, cv2.THRESH_BINARY + cv2.THRESH_OTSU)[1], cv2.cvtColor(original, cv2.COLOR_BGR2GRAY)]
    for t in tries:
        for b in zxingcpp.read_barcodes(t, formats=zxingcpp.BarcodeFormat.QRCode):
            if b.text.startswith("BMP1|"):
                return b.text
    return None


def process(data: bytes, page: int, layout: dict, o: Options) -> Result:
    res = Result()
    try:
        img = load_page(data, page)
    except PageError as e:
        res.errorCode, res.error = e.code, str(e)
        return res
    except Exception as e:  # a damaged file must not stop the batch
        res.errorCode, res.error = "UNREADABLE", "The image could not be read."
        res.log.append(f"{type(e).__name__}: {e}")
        return res
    res.originalJpeg = jpeg(img, 80)
    res.log.append(f"loaded {img.shape[1]}x{img.shape[0]}")
    gray = cv2.cvtColor(img, cv2.COLOR_BGR2GRAY)
    try:
        all_ids = {m["id"] for pg in layout["pages"] for m in pg["markers"]}
        markers = find_markers(gray, all_ids)
        pg, mine = pick_page(markers, layout)
        res.log.append(f"markers found: {sorted(markers)}; page {pg['pageNo']}")
        norm, res.rotation = straighten(img, pg, mine, layout, res.log)
    except PageError as e:
        res.errorCode, res.error = e.code, str(e)
        return res
    res.pageNo = pg["pageNo"]
    ngray = cv2.cvtColor(norm, cv2.COLOR_BGR2GRAY)
    ink = flatten(ngray)
    black = black_level(ink, pg)
    sharp = float(cv2.Laplacian(ngray, cv2.CV_64F).var())
    res.quality = {"sharpness": round(sharp, 1), "blackLevel": round(black, 3), "markers": len(mine), "rotation": res.rotation}
    reasons = []
    if len(mine) < 4:
        reasons.append("a corner marker is missing")
    if black < 0.45:
        reasons.append("the scan is faint")
    if sharp < 120:
        reasons.append("the scan is blurred")
    res.lowQuality = bool(reasons)
    if reasons:
        res.log.append("low quality: " + ", ".join(reasons))
    res.qr = read_qr(norm, pg["qr"], img)
    res.log.append(f"qr: {res.qr or 'not readable'}")

    def read(group: list[dict], off: tuple[float, float]) -> tuple[list[float], list[dict]]:
        fills, out = [], []
        for b in group:
            x, y, r = b["x"] * PX_PER_MM + off[0], b["y"] * PX_PER_MM + off[1], b["r"] * PX_PER_MM
            f = fill_of(ink, x, y, r, black)
            fills.append(f)
            out.append({"label": b["value"], "fill": round(f, 4), "x": round(x, 1), "y": round(y, 1), "r": round(r, 1)})
        return fills, out

    def mark(group: list[dict], off) -> dict:
        fills, out = read(group, off)
        cls, opts, conf = classify(fills, [b["value"] for b in group], o)
        return {"class": cls, "options": opts, "confidence": conf, "bubbles": out}

    roll_off = block_offset(ink, [b for d in pg["roll"] for b in d["bubbles"]])
    res.roll = [mark(d["bubbles"], roll_off) for d in pg["roll"]]
    res.set = mark(pg["sets"], block_offset(ink, pg["sets"]))

    res.answers = []
    qs = [q for q in pg["questions"] if o.questionCount <= 0 or q["no"] <= o.questionCount]
    # Shifts are measured per group of five neighbouring questions in the same column.
    columns: dict[float, list[dict]] = {}
    for q in qs:
        columns.setdefault(q["options"][0]["x"], []).append(q)
    shifts = []
    for col in columns.values():
        for i in range(0, len(col), 5):
            block = col[i:i + 5]
            off = block_offset(ink, [b for q in block for b in q["options"]])
            shifts.append(off)
            for q in block:
                m = mark(q["options"], off)
                res.answers.append({"no": q["no"], **m})
    res.answers.sort(key=lambda a: a["no"])
    if shifts:
        worst = max((dx * dx + dy * dy) ** 0.5 for dx, dy in shifts) / PX_PER_MM
        res.log.append(f"largest local shift {worst:.2f} mm")
        res.quality["maxShiftMm"] = round(worst, 3)
    confs = [a["confidence"] for a in res.answers] + [d["confidence"] for d in res.roll]
    res.confidence = round(float(np.mean(confs)), 4) if confs else 0.0
    counts: dict[str, int] = {}
    for a in res.answers:
        counts[a["class"]] = counts.get(a["class"], 0) + 1
    res.log.append("answers: " + ", ".join(f"{k} {v}" for k, v in sorted(counts.items())))
    res.normalizedJpeg = jpeg(norm, 82)
    res.ok = True
    return res
