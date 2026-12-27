#!/usr/bin/env python3
# Authored with LLM assistance, changes must be reviewed and owned by a human.
# Initial version reviewed and owned by @Droxous
"""Turns the built plugin manifest into the custom repository file that Dalamud reads."""
import json
import sys
from time import time

REPOSITORY = "https://github.com/Droxous/FFXIV-ADDON"
# Always the newest release, so the address in Dalamud's settings never changes.
DOWNLOAD = f"{REPOSITORY}/releases/latest/download/latest.zip"


def entry(manifest, changelog, now):
    return {
        **manifest,
        "Changelog": changelog.strip(),
        "LastUpdate": str(int(now)),
        "DownloadLinkInstall": DOWNLOAD,
        "DownloadLinkUpdate": DOWNLOAD,
        "DownloadLinkTesting": DOWNLOAD,
        "IsHide": False,
        "IsTestingExclusive": False,
        "DownloadCount": 0,
    }


if __name__ == "__main__":
    with open(sys.argv[1], encoding="utf-8-sig") as file:
        manifest = json.load(file)
    with open(sys.argv[2], encoding="utf-8-sig") as file:
        notes = file.read()
    json.dump([entry(manifest, notes, time())], sys.stdout, indent=2, ensure_ascii=False)
