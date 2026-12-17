"""Check a short HOSE_SMOKE Integration session after the final status click."""
import os
from pathlib import Path
import sys

log = Path(sys.argv[1]) if len(sys.argv)>1 else Path(os.environ["LOCALAPPDATA"])/"SentryHose.log"
run = log.read_text(encoding="utf-8").rsplit("Ready. F to grab",1)[-1]
def check(text, count=1):
    if run.count(text)<count:
        raise SystemExit(f"Missing {count} occurrences of {text}")
for size in ("0.5","1.5"):
    check(f"Blueprint size={size} count=(1, 600) validation=OK")
    check(f"Copy size={size} independent=True")
check("unlocked=True",4)
check("Before merge linked=True route=True",2)
check("Released on merge=2")
check("Merged receiver free=True rejected=True sameGrid=True",2)
check("Grid paste reels=2 free=True sameSystem=True",2)
check("usable=False",6)
check("usable=True",4)
check("Native weld survival=True result=(True, False) progress=1",2)
check("prepaid=0 inventory=0",6)
for action in ("Rewind","Attach","Automatic","Status"):
    check(f"Rendered click {action} enabled=True visible=True",4 if action in ("Automatic","Status") else 2)
check("Hose retracted",2)
check("Auto rewind off")
check("Connected | 25 m | Auto rewind on")
check("Connected | 150 m | Auto rewind on")
check("Inventory route A to B=True, B to A=True",2)
check("Panel pressed",12)
check("enabled=True visible=True",12)
for failure in ("visible=False","enabled=False","Button failure", "QA weld ", "QA copy ", "QA integration ", "Exception"):
    if failure in run:
        raise SystemExit(failure)
print("Live integration checks passed")
