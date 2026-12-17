# Short single-player integration run

Use an isolated HOSE_SMOKE output and a disposable single-player QA world. The fixture changes the world, creates test grids, and temporarily uses survival rules for the welder. Keep it out of release builds and personal saves.

Use an on-foot player with open space around the camera. Put an `Integration` marker and a `Command` file containing `open large` in the diagnostic Mods directory before launch. Use the same companion content as the release. Wait for the QA world to load, then create `TestWorldReady` in the diagnostic Mods directory.

The test places its own powered reels and receivers, validates both blueprints, pastes independent copies, checks the build stages and uses the native survival welder. It connects each copy, merges each receiver onto the corresponding grid and checks that both links release. It then invokes OnClick on the rendered terminal controls in this order.

1. Read Status.
2. Switch Automatic off and on.
3. Attach, check the connected Status, then Rewind.

Wait for the 150 m reel to retract and replace the Command contents with `open small`. After the 25 m reel retracts, run `python Tests/integration.py` before restarting. The checker also accepts a saved plugin log path. It checks all twelve button invocations and the inventory routes in both directions.

For the separate save and reload fixture, run `python Tests/reload_log.py <save-log> <reload-log> [retail-log]` on logs from two different SE2 launches. The optional third log checks a fresh load of the same save with the packaged build. For the orbit and deck fixture use `python Tests/direct_log.py <log> --release` and `python Tests/slack_log.py <log>`. Review the largest frame changes alongside hit counts. Each movement sample tracks the largest displacement at 19 evenly spaced fractions of the rendered length, so changes in payout can also move the sampled locations.

For the audio check, use `audio large` with the reel close by. Listen for Button, Connector and the retracting piston motor in sequence. Sound must be verified separately. Remove TestWorldReady and close the test game without saving. The release script runs the independent content, core and retail binding checks.

## Backpack tool and seat regression

In a non-Creative session, connect a powered hose to the backpack. Start with an empty component inventory and a partially built conveyor hatch. Equip the hand welder. The backpack coupling must remain seated when the equipped tool takes control. Open the linked inventory, transfer the outstanding components into the suit, close the inventory and finish welding. Check the component delta and confirm the hose is still attached. Switch to an empty hand, then back to the welder. Enter a cockpit while connected. The hose must retract and the remote inventory must stop being available.
