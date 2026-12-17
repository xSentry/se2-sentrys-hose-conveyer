"""Summarize a monitored HOSE_SMOKE session. No game or save changes."""
from pathlib import Path
import re, sys, csv, statistics as stats
from datetime import datetime

def check(file, samples):
    rows = list(csv.DictReader(samples.open(encoding="utf-8-sig")))
    if not rows:
        raise ValueError("No process samples")
    start = datetime.fromisoformat(rows[0]["local_time"]).timestamp()
    finish = datetime.fromisoformat(rows[-1]["local_time"]).timestamp()
    links = []
    errors = []
    for line in file.open(encoding="utf-8-sig",errors="replace"):
        try:
            t = datetime.fromisoformat(line[:19]).timestamp()
        except ValueError:
            continue
        if not start-15 <= t <= finish+1:
            continue
        if "Exception:" in line or "Hose error" in line:
            errors.append(line)
        match = re.search(r"Endurance frames=(\d+) links=(\d+) routes=(\d+) managed=(\d+)",line)
        if match:
            links.append((t,*map(int,match.groups())))
    duration = int(rows[-1]["elapsed_seconds"])
    print("Elapsed seconds",duration)
    print("Responding samples",sum(r["responding"]=="True" for r in rows),"of",len(rows))
    for label in ("private_MB","working_MB","handles"):
        values=[int(r[label]) for r in rows]
        print(label,"min",min(values),"max",max(values),"first 10 min median",stats.median(values[:20]),"last 10 min median",stats.median(values[-20:]))
    if not links:
        raise ValueError("No heartbeat samples")
    print("Heartbeat samples",len(links),"server frames",links[-1][1],"minimum live links",min(x[2] for x in links),"minimum two-way routes",min(x[3] for x in links))
    print("Plugin exceptions",len(errors))
    if duration<900 or len(links)<15 or any(x[2:4]!=(20,20) for x in links) or errors or any(int(r["elapsed_seconds"])-int(l["elapsed_seconds"])>75 for l,r in zip(rows,rows[1:])):
        raise SystemExit("Full duration and continuity criteria not met")
    print("15-minute continuity check passed.")

if __name__=="__main__":
    check(Path(sys.argv[1]),Path(sys.argv[2]))


