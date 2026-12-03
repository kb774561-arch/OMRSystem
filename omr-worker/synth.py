"""Makes artificial scans with known answers, from a real printed-sheet PDF and its coordinate map."""
from __future__ import annotations

import cv2
import numpy as np
import pymupdf

DPI = 200
S = DPI / 25.4  # pixels per mm
PAD = 170  # white margin that distort() adds, in pixels


def render(pdf: bytes, page_index: int) -> np.ndarray:
    with pymupdf.open(stream=pdf, filetype="pdf") as doc:
        p = doc[page_index].get_pixmap(dpi=DPI, alpha=False)
        img = np.frombuffer(p.samples, np.uint8).reshape(p.height, p.width, p.n)
        return cv2.cvtColor(img, cv2.COLOR_RGB2BGR if p.n == 3 else cv2.COLOR_GRAY2BGR).copy()


def mark(img: np.ndarray, b: dict, rng: np.random.Generator, strength: float = 1.0, cover: float = 0.95, colour=(60, 25, 20)):
    """Pen mark: a slightly off-centre, rough blob. strength 1 = dark ink, lower = faint."""
    r = b["r"] * S * cover
    cx, cy = b["x"] * S + rng.normal(0, 0.10 * r), b["y"] * S + rng.normal(0, 0.10 * r)
    n = 14
    ang = np.linspace(0, 2 * np.pi, n, endpoint=False)
    rad = r * (1 + rng.normal(0, 0.06, n))
    pts = np.stack([cx + rad * np.cos(ang), cy + rad * np.sin(ang)], 1)
    m = int(r * 1.6) + 3
    x0, y0 = max(0, int(cx) - m), max(0, int(cy) - m)
    roi = img[y0:y0 + 2 * m, x0:x0 + 2 * m]  # only the area around the mark is redrawn
    layer = np.zeros(roi.shape[:2], np.uint8)
    cv2.fillPoly(layer, [np.int32(np.round((pts - [x0, y0]) * 16))], 255, cv2.LINE_AA, 4)
    a = (layer.astype(np.float32) / 255 * strength)[..., None]
    roi[:] = np.clip(roi * (1 - a) + np.array(colour, np.float32) * a, 0, 255).astype(np.uint8)


def cross(img: np.ndarray, b: dict):
    r, c = b["r"] * S * 0.9, (b["x"] * S, b["y"] * S)
    for sx in (1, -1):
        cv2.line(img, (int(c[0] - r), int(c[1] - sx * r)), (int(c[0] + r), int(c[1] + sx * r)), (60, 25, 20), 2, cv2.LINE_AA)


def fill(img: np.ndarray, page: dict, answers: dict[int, str], rng, roll: str | None = None, set_code: str | None = None, **kw):
    for q in page["questions"]:
        for o in q["options"]:
            if o["value"] in answers.get(q["no"], ""):
                mark(img, o, rng, **kw)
    if roll is not None:
        for d, ch in zip(page["roll"], roll.rjust(len(page["roll"]))):
            for b in d["bubbles"]:
                if b["value"] == ch:
                    mark(img, b, rng, **kw)
    if set_code:
        for b in page["sets"]:
            if b["value"] == set_code:
                mark(img, b, rng, **kw)


def distort(img: np.ndarray, rng, angle=0.0, persp=0.0, blur=0.0, noise=0.0, shadow=0.0, brightness=0.0, contrast=1.0, quarter=0, scale=1.0) -> np.ndarray:
    h, w = img.shape[:2]
    pad = PAD
    out = cv2.copyMakeBorder(img, pad, pad, pad, pad, cv2.BORDER_CONSTANT, value=(250, 250, 250))
    H, W = out.shape[:2]
    if angle or scale != 1.0:
        out = cv2.warpAffine(out, cv2.getRotationMatrix2D((W / 2, H / 2), angle, scale), (W, H), borderValue=(250, 250, 250), flags=cv2.INTER_CUBIC)
    if persp:
        d = persp * W
        src = np.float32([[0, 0], [W, 0], [W, H], [0, H]])
        dst = src + rng.uniform(0, d, (4, 2)).astype(np.float32) * np.float32([[1, 1], [-1, 1], [-1, -1], [1, -1]])
        out = cv2.warpPerspective(out, cv2.getPerspectiveTransform(src, dst), (W, H), borderValue=(250, 250, 250), flags=cv2.INTER_CUBIC)
    f = out.astype(np.float32)
    if shadow:
        f *= np.linspace(1.0, 1.0 - shadow, W, dtype=np.float32)[None, :, None]
    f = (f - 128) * contrast + 128 + brightness
    if noise:
        f += rng.normal(0, noise, f.shape)
    out = np.clip(f, 0, 255).astype(np.uint8)
    if blur:
        out = cv2.GaussianBlur(out, (0, 0), blur)
    for _ in range(quarter % 4):
        out = cv2.rotate(out, cv2.ROTATE_90_CLOCKWISE)
    return out


def encode(img: np.ndarray, ext=".jpg") -> bytes:
    return cv2.imencode(ext, img, [cv2.IMWRITE_JPEG_QUALITY, 85] if ext == ".jpg" else [])[1].tobytes()


def to_pdf(images: list[np.ndarray]) -> bytes:
    doc = pymupdf.open()
    for im in images:
        h, w = im.shape[:2]
        p = doc.new_page(width=w * 72 / DPI, height=h * 72 / DPI)
        p.insert_image(p.rect, stream=encode(im))
    return doc.tobytes()


def to_tiff(images: list[np.ndarray]) -> bytes:
    ok, buf = cv2.imencodemulti(".tiff", images)
    assert ok
    return buf.tobytes()
