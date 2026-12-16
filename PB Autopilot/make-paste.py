# Makes the text to paste into the programmable block from the full script.
# The game takes at most 100,000 characters in a block's editor, and the full script with its instructions is longer,
# so this leaves out the comment lines, blank lines and indentation. The code itself is unchanged.
#   python make-paste.py        writes "Protogen Systems - Route Autopilot (paste this).cs" beside the script
import os, sys

LIMIT = 100000
here = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(here, "Protogen Systems - Route Autopilot.cs")
OUT = os.path.join(here, "Protogen Systems - Route Autopilot (paste this).cs")
HEAD = ("// Protogen Systems - Route Autopilot v1 - flies a flight list you put in this block's Custom Data.\n"
        "// This is the short form for pasting into the block (the game's editor takes 100,000 characters).\n"
        "// Instructions: the Steam Workshop page, or the full script with comments, \"Protogen Systems - Route Autopilot.cs\",\n"
        "// at github.com/DrummDrumm/SDX2-Route-Planner (PB Autopilot folder). Quick start: put a flight list in this\n"
        "// block's Custom Data under its Flight List tag and run the block with the argument  go\n")


def make():
    src = open(SRC, encoding="utf-8").read().lstrip("﻿").replace("\r\n", "\n")
    out = []
    for line in src.split("\n"):
        t = line.strip()
        if not t or t.startswith("//"):
            continue
        out.append(t)
    text = HEAD + "\n".join(out) + "\n"
    open(OUT, "w", encoding="utf-8", newline="\n").write(text)
    return text


if __name__ == "__main__":
    text = make()
    print("%d characters (the game's limit is %d)" % (len(text), LIMIT))
    if len(text) > LIMIT:
        print("TOO LONG for a programmable block")
        sys.exit(1)
