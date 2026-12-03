# OMRSystem

Examination and OMR (bubble sheet) management system for a school science department: question bank, paper sets, OMR sheets, scanning, marking and results.

| Folder | What it holds |
|---|---|
| `frontend/` | Website (React, TypeScript, Vite) |
| `backend/` | API (ASP.NET Core 9, PostgreSQL) |
| `omr-worker/` | Bubble sheet reader (Python, OpenCV) |
| `scripts/` | Start, stop and demo scripts for Windows |
| `assets/` | Fonts and school pictures |
| `sample-data/` | Example papers with made-up data |

## What you need

Windows, .NET SDK 9, Node.js, Python 3.13 and PostgreSQL 18.

## Start

```powershell
powershell -ExecutionPolicy Bypass -File scripts\start-all.ps1
```

The first start downloads the packages, so it takes a few minutes. Then open http://localhost:5180. Stop everything with `scripts\stop-all.ps1`.

The demo accounts and their shared password are in `backend/BMPatel.Infrastructure/Seed/DbSeeder.cs`. They are for trying the system only. Change them before real use.

## Good to know

- Passwords and keys are created on each computer and are not stored in this repository.
- The reader was tested on computer-made scans only, not yet on real scanned paper.
- The exam patterns are for school practice. They are not official GUJCET or NEET papers.
