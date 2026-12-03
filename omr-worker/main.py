"""HTTP service around the OMR engine. Listens on this computer only; the BM Patel API is the only caller."""
import hmac
import json
import os
from dataclasses import asdict

from fastapi import Depends, FastAPI, File, Form, Header, HTTPException, UploadFile

import engine

API_KEY = os.environ.get("OMR_API_KEY", "")
app = FastAPI(title="BM Patel OMR worker", docs_url=None, redoc_url=None, openapi_url=None)


def check_key(x_api_key: str = Header(default="")):
    if not API_KEY:
        raise HTTPException(503, "OMR_API_KEY is not set.")
    if not hmac.compare_digest(x_api_key, API_KEY):
        raise HTTPException(401, "Wrong API key.")


@app.get("/health")
def health():
    return {"ok": True}


# Plain "def" functions run in a thread pool, so heavy image work does not block the health check.
@app.post("/pages", dependencies=[Depends(check_key)])
def pages(file: UploadFile = File(...)):
    try:
        return {"count": engine.page_count(file.file.read())}
    except engine.PageError as e:
        raise HTTPException(422, str(e))
    except Exception:
        raise HTTPException(422, "The file could not be read.")


@app.post("/process", dependencies=[Depends(check_key)])
def process(file: UploadFile = File(...), page: int = Form(...), layout: str = Form(...), options: str = Form(...)):
    return asdict(engine.process(file.file.read(), page, json.loads(layout), engine.Options.parse(options)))
