#!/usr/bin/env python3
"""Write a release tag (v1.2.3) into the export presets: the version everywhere, and the phone app's released name.

Only for the copy a release is built from; the presets in Git stay those of the development app.
"""
import pathlib
import re
import sys

match = re.fullmatch(r"v(\d+)\.(\d{1,2})\.(\d{1,2})", sys.argv[1] if len(sys.argv) == 2 else "")
if not match:
    sys.exit("usage: set-version.py v1.2.3 (the last two at most 99)")
major, minor, patch = map(int, match.groups())
version = f"{major}.{minor}.{patch}"
values = {
    "application/short_version": f'"{version}"',
    "application/version": f'"{version}"',
    "application/file_version": f'"{version}.0"',
    "application/product_version": f'"{version}.0"',
    "version/name": f'"{version}"',
    # a phone only installs an update whose number is higher
    "version/code": str(major * 10000 + minor * 100 + patch),
    "package/unique_name": '"dev.opencity.game"',
    "package/name": '"opencity"',
}
path = pathlib.Path(__file__).resolve().parent.parent / "game" / "export_presets.cfg"
text = path.read_text()
for key, value in values.items():
    text, found = re.subn(rf"^{re.escape(key)}=.*$", f"{key}={value}", text, flags=re.M)
    if found != 1:
        sys.exit(f"{path}: {key} is there {found} times, not once")
path.write_text(text)
print(f"version {version}")
