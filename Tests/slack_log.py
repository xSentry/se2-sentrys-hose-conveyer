"""Run after the SE2 orbit test with the deckcheck fixture."""
import re
import sys
from pathlib import Path

log = Path(sys.argv[1]).read_text(encoding="utf-8-sig")
for capacity, reserve in ((25,5),(150,30)):
    curve = {}
    for entry in re.findall(rf" Reserve {capacity} (.*)", log):
        values = dict(re.findall(r"(\w+)=(\S+)", entry))
        assert values["blocked"] == "False" and float(values["payout"]) <= capacity, entry
        curve[float(values["left"])] = float(values["bend"])
    assert curve[reserve] > curve[reserve/2] > curve[.25], curve
    decks = re.findall(rf" Deck {capacity} drop=([02]) ok=True hits=0 contact=(\d+)/99", log)
    deck = {int(phase):int(n) for phase,n in decks}
    assert deck[2] > 45 and deck[2] > deck[0], deck
    print(f"{capacity} m held and released deck contact {deck[0]}/99 and {deck[2]}/99")
pulls = re.findall(r" Pull angle=([-0-9.]+) bend=([0-9.]+).*?blocked=False",log)
assert len(pulls)>=4 and all(float(bend)>.1 for _,bend in pulls), pulls
print("Over-reel, lateral, vertical and reverse 65 m pulls all curved.")
