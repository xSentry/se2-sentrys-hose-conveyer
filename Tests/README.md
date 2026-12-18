# Single-player test matrix

Run Release.ps1 to build the standard DLL and verify the desktop package. The static tests validate content IDs and all three prefab chains. RetailChecks loads the retail assemblies in a separate process and exercises the renderer API with graphics disabled. Tests/Program.cs checks the state machine, finite geometry, length limits, backpack routing and 1,000 deflected cable paths.

## Live diagnostic build

Use a separate output directory and a disposable creative world. HOSE_SMOKE modifies the world. Keep all diagnostic output outside the distribution folder. A normal release contains none of the fixture code.

    dotnet build Plugin -c Release -p:DefineConstants=HOSE_SMOKE -p:OutputPath=C:\Temp\HoseQA

Load the matching companion project for this world and verify the save name in the current game log before creating an empty Mods/TestWorldReady file next to the diagnostic DLL. Remove that marker before restarting. The harness uses virtual aim and actions, plus the game’s own block placer and conveyor systems. It does not automate physical input. The toolbar test uses empty slot 9 and restores it afterwards.

The StressTest marker in the same directory enables the 40-grid fixture. It checks server-side item counts, client links, loss of a receiver, disabled power, native terminal element creation and repeated serialization of records. The additional Endurance marker keeps the 20 linked pairs alive. Limit a stability run to about 15 minutes. Capture process memory and responsiveness at 30-second intervals and record the plugin log. Tests/endurance.py expects local_time, elapsed_seconds, private_MB, working_MB, cpu_seconds, handles and responding in a CSV file. Close the game after each test. The MultiTest marker is for the original two-reel save fixture only.

The in-memory round trip covers the plugin record format. Actual world reloads, UI clicks, survival progression, long-distance streaming, audio playback and blueprint behavior need separate integration checks.


## Slack and direct routing

Use `link-motion-orbit-power-deckcheck` in the diagnostic Compare file. Set Pose to `grab 540` and wait for orbit sample 360. Test `orbitclosedouble 540` through sample 720 and `orbitclosereverse 540` through sample 360. Hold still for a second before using `fallgrip` to drop the end. Use `return` and wait for retraction before switching Compare to `small-link-motion-orbit-power` in the same world and repeating the checks.

Pass a fresh run log to `python Tests/direct_log.py` and `python Tests/slack_log.py`. The latter checks taper, four long pull orientations and the 12 m raised-support fixture. Its contact count samples 99 positions with a 5 cm downward sphere sweep. The deck fixture holds both ends in place while changing the load on the flexible section. The separate landing logs measure the free coupling.

The orbit log also records jump in metres, the largest frame-to-frame displacement among 19 interior samples at equal fractions of the rendered arc. These samples include movement of the hand and changes in paid length. They are not fixed material points. Check the peak as well as the typical values. A lap can return to the correct length even when a transition is abrupt.

The standalone tests also check contact along a sloped deck with two level landings and convergence of a one-metre change in free-span depth.
## Recessed reel and ramp

Use a separate test save with the recessed outlet, sloped steel panels and raised walkway. The smoke plugin reads the optional Ramp file in its own Mods directory. The first three fields are lateral, vertical and forward metres relative to the initial level camera. Add carry as the fourth field to move the hand across the scene before releasing it. Keep View set to off during pickup. After release the optional View file accepts six numbers for the camera and focus positions in the same frame.

Check the final rendered curve and head after release. Ground counts vertical support within 5 cm among 99 samples. Contact adds four lateral probes for the interior 79 samples. Ramp reports the maximum downward distance and count over the central sloping panels in the HoseRamp17 scene. The gap reading covers the entire interior including the open vertical run from the railing to the lower deck. Check the image alongside these measurements.

## Resting ribs

Run the ramp check with the camera fixed near the outlet and over the railing. For each view allow the coupling to settle and wait for the detailed models to load. Check the Rib sample lines for a nonzero rib count, zero transform updates and unchanged rendered length for three consecutive seconds. Turn gives the maximum angle in degrees between adjacent rubber sections. Moving the view changes which sections render in high detail. The standalone tests check submillimetre noise, changes in sampling density, waking the display and 80 alignments of the liner through two right angles.

## Full restart check

Use an isolated copy named HoseGate19 with the diagnostic plugin. Place StressTest, Endurance and SaveGate in its Mods directory. Set TestWorldReady only after confirming the loaded save. The fixture creates 40 powered grids, transfers a plate both ways in 50 rounds per pair, connects 20 rendered hoses, sets one rewind override, releases two ends and creates a HoseRestore save. Record its name from the success log. Close the game after the save completes.

Move all four markers outside Mods. Set VerifyGate and reopen the new isolated save in a fresh game process. It checks the restored network and performs two counted transfers per active link. Allow at least two Gate restored lines. Run python Tests/reload_log.py with the save and reload plugin logs in that order. VerifyGate transfers test cargo and is intended only for this fixture. Remove it before any other test. The diagnostic build and all test markers stay outside the release.
