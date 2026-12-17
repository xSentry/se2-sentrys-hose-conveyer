"""Check the mixed powered 20-pair fixture across two separate SE2 processes."""
from pathlib import Path
import re
import sys

saved, restored = [Path(p).read_text(encoding="utf-8-sig") for p in sys.argv[1:3]]
for log in (saved, restored):
    for error in ("Exception", "Cargo test", "Hose save:", "QA failed", "Stress failed", "Hose error"):
        if error in log:
            raise SystemExit(error)
assert "Stress passed: 20 concurrent server pairs, 1000 link cycles, 2000 transfers with counts verified" in saved
assert "Rendered link count 20" in saved
assert saved.count("QA drop before save") == 2
assert re.search(r"Gate saving linked=18 loose=[012] faces=8", saved)
assert "QA saved Success HoseRestore" in saved
assert restored.count("Gate restored=18 small=9 large=9 visible=18 manual=1 routes=18 loose=0 faces=8 roll=18")>=2
assert "Gate transfer passed 36" in restored
for direction in ("out", "back"):
    assert restored.count(f"Steel plate {direction} source=0 destination=1") == 18
print("Reload verified: 9 compact and 9 industrial reels, 8 hatches, 18 indexed heads, 1 manual override, 36 transfers.")

if len(sys.argv)>3:
    retail = Path(sys.argv[3]).read_text(encoding="utf-8-sig")
    assert retail.count("Loaded 20 hose settings")==1
    assert retail.count("Hose connected")==18
    for capacity in (25,150):
        assert len(re.findall(rf"Hose connected.*?\b{capacity} m",retail))==9
    for error in ("Exception","Hose error","Hose released","Hose disconnected","Saved hose parked","HOSE_SMOKE"):
        assert error not in retail, error
    print("Installed build restored the same number of links after a cold start.")
