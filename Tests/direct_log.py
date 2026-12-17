"""Check the SE2 smoke build's carry tests for direct routing after each lap."""
import re
import sys
from pathlib import Path

log = Path(sys.argv[1]).read_text(encoding="utf-8-sig")
runs = []
for line in log.splitlines():
    match = re.search(r" Orbit (\d+) (.*)", line)
    if not match:
        continue
    tick = int(match[1])
    if not tick and (not runs or runs[-1][-1][0]):
        runs.append([])
    runs[-1].append((tick, {k:float(v) for k,v in re.findall(r"(\w+)=([-0-9.]+)", match[2])}))

assert runs, "No orbit samples"
for index, frames in enumerate(runs, 1):
    end = frames[-1][0]
    assert end in (360,720) and set(k for k,_ in frames)==set(range(end+1)), "Incomplete run"
    start = frames[0][1]["len"]
    assert any(p["guide"] for _,p in frames), "No obstacle encountered"
    for tick, p in frames:
        assert not p["hit"] and p["err"] < 1, (index,tick,p)
        if tick%180==0:
            assert p["guide"]==0 and abs(p["turns"])<.05 and abs(p["len"]-start)<.02, (index,tick,p)
    jumps = sorted(p["jump"] for tick,p in frames if tick)
    print(f"Frame displacement p95={jumps[int(.95*(len(jumps)-1))]:.3f} m, "
          f"peak={jumps[-1]:.3f} m, over 1 m={sum(j>1 for j in jumps)}")
    print(f"Run {index}: {len(frames)} samples, {end//180} laps, returned to {start:.3f} m without winding")

if "--release" in sys.argv[2:]:
    assert [r[-1][0] for r in runs] == [360,720,360]*2, "Run both sizes in both directions"
    assert all(v in log for v in ("Bench complete round trips=54", "Client/server round trips=54",
        "Large ring rejected", "Range check 25m span=23", "Range check 150m span=148",
        "link-motion-orbit-power-deckcheck", "small-link-motion-orbit-power"))
    assert log.count("Hose retracted") >= 2
    for failure in ("Exception", "Empty rewind", "blocked=True", "Hose error"):
        assert failure not in log, failure
    # Compare equal arc fractions, not individual physical links. This flags
    # large discontinuities for review even when the static sweeps pass.
    peak = max(p["jump"] for frames in runs for tick,p in frames if tick)
    assert peak < 1, f"Inspect the route change of {peak:.3f} m"
    print("Both reel sizes passed the full orbit and conveyor checks.")
