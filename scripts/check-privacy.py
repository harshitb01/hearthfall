#!/usr/bin/env python3
"""Check the source manifest and every architecture in an optionally signed app."""

import argparse
import plistlib
import re
import subprocess
from pathlib import Path

ALLOWED = {
    "com.apple.security.app-sandbox",
    "com.apple.security.files.user-selected.read-only",
    "com.apple.security.files.bookmarks.app-scope",
}


def check_entitlements(actual, location):
    if not isinstance(actual, dict):
        raise ValueError(f"{location} does not contain an entitlement dictionary")
    unexpected = sorted(set(actual) - ALLOWED)
    required = sorted(key for key in ALLOWED if actual.get(key) is not True)
    if unexpected or required:
        details = []
        if unexpected:
            details.append(f"unexpected entitlements {', '.join(unexpected)}")
        if required:
            details.append(f"required entitlements missing or off {', '.join(required)}")
        raise ValueError(f"{location} has {' and '.join(details)}")


def check_app(app):
    subprocess.run(
        ["/usr/bin/codesign", "--verify", "--all-architectures", "--deep", "--strict", app],
        check=True,
    )
    contents = app / "Contents"
    with (contents / "Info.plist").open("rb") as file:
        executable = contents / "MacOS" / plistlib.load(file)["CFBundleExecutable"]
    architectures = subprocess.check_output(
        ["/usr/bin/lipo", "-archs", executable], text=True
    ).split()
    if set(architectures) != {"arm64", "x86_64"}:
        raise ValueError("Expected both Intel and Apple silicon in the signed app")
    for architecture in architectures:
        output = subprocess.check_output(
            ["/usr/bin/codesign", "-d", "--verbose=2", "--arch", architecture,
             "--entitlements", ":-", app],
            stderr=subprocess.STDOUT,
        )
        flags = re.search(rb"^CodeDirectory .+ flags=0x([0-9a-fA-F]+)\(", output, re.MULTILINE)
        if flags is None or not (int(flags[1], 16) & 0x10000):  # CS_RUNTIME
            raise ValueError(f"Hardened Runtime is off for {architecture}")
        match = re.search(rb"<\?xml\b.*?</plist>", output, re.DOTALL)
        if match is None:
            raise ValueError(f"Could not read signed entitlements for {architecture}")
        check_entitlements(plistlib.loads(match.group()), f"The {architecture} signature")
    print(f"The signed app passed for {', '.join(architectures)}.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("app", nargs="?", type=Path, help="path to a signed Hearthfall.app")
    args = parser.parse_args()
    manifest = Path(__file__).resolve().parent.parent / "Privacy.entitlements"
    try:
        with manifest.open("rb") as file:
            check_entitlements(plistlib.load(file), "Privacy.entitlements")
        print("Privacy.entitlements passed.")
        if args.app:
            check_app(args.app.resolve())
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        parser.exit(1, f"Privacy check failed. {error}\n")


if __name__ == "__main__":
    main()
