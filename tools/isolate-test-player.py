#!/usr/bin/env python3
"""Gives a test copy of the game its own settings folder and registry key.

A Windows player keeps openvco.json, its saved window size and its log under the product name. A test build has the same
product name as the game itself, so it would read and write the settings of the person who plays on this machine. Run this
once on every test build, before its first start:

    python tools/isolate-test-player.py D:/some-test-build/OpenVCO2007_Data [NAME]

NAME must have the 17 letters of "OpenVCO2007Client" (default: OpenVCO-TestPlays). The name stands in two files and both must
be changed: app.info alone is not enough, the player reads globalgamemanagers. Afterwards the settings are in
%USERPROFILE%/AppData/LocalLow/DefaultCompany/NAME/. Never run it on a build people play or on one that is released.
"""
import pathlib
import sys

OLD = b"OpenVCO2007Client"


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    data = pathlib.Path(sys.argv[1])
    new = (sys.argv[2] if len(sys.argv) > 2 else "OpenVCO-TestPlays").encode("ascii")
    if len(new) != len(OLD) or new == OLD:
        sys.exit(f"the name needs exactly {len(OLD)} letters and must not be the game's own")
    if "Builds" in data.resolve().parts:
        sys.exit("this is the build people play: not touched")
    managers = data / "globalgamemanagers"
    raw = managers.read_bytes()
    mark = len(OLD).to_bytes(4, "little")
    if mark + OLD in raw:
        managers.write_bytes(raw.replace(mark + OLD, mark + new))
    elif mark + new not in raw:
        sys.exit("the product name was not found in globalgamemanagers: nothing changed")
    info = data / "app.info"
    lines = info.read_text(encoding="utf-8").splitlines()
    lines[1] = new.decode()
    info.write_text("\n".join(lines), encoding="utf-8", newline="\n")
    print("settings folder: LocalLow/" + lines[0] + "/" + lines[1])


if __name__ == "__main__":
    main()
