# Wraps the script the way the game compiles a PB script: inside a MyGridProgram subclass, with its usings.
# What is wrapped is the text that gets pasted into the block (..\make-paste.py makes it from the full script),
# and it must fit the game's 100,000 characters.
import os, sys
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, ".."))
import importlib
paste = importlib.import_module("make-paste")
src = paste.make()
if len(src) > paste.LIMIT:
    sys.exit("the script to paste is %d characters: over the game's %d" % (len(src), paste.LIMIT))
head = ("using System;using System.Collections;using System.Collections.Generic;using System.Collections.Immutable;using System.Linq;"
        "using System.Text;using Sandbox.ModAPI.Ingame;using Sandbox.ModAPI.Interfaces;using SpaceEngineers.Game.ModAPI.Ingame;"
        "using VRage;using VRage.Collections;using VRage.Game;using VRage.Game.Components;using VRage.Game.GUI.TextPanel;"
        "using VRage.Game.ModAPI.Ingame;using VRage.Game.ModAPI.Ingame.Utilities;using VRage.Game.ObjectBuilders.Definitions;using VRageMath;\n"
        "namespace PbCheck{public partial class Program:MyGridProgram{\n")
os.makedirs(os.path.join(here, "obj"), exist_ok=True)
open(os.path.join(here, "obj", "Wrapped.cs"), "w", encoding="utf-8").write(head + src + "\n}}\n")
