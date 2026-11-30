# TODO

## Assets (art pass, milestone M4)
- [ ] Replace the capsule voters with person models (download character assets; import as FBX into `Assets/Models/`, rebuild the `Voter` prefab keeping the child names `Body`, `ServingRing`, `InvalidMarker`, `Badge_*`, or update `VoterView`/`SceneBuilder`).
- [ ] Optional: walk/idle animations driven by `VoterView` movement.
- [ ] Replace the table, booth and urn primitives with proper models (keep `VoterPoint`, `Indicator`, `Staff` children).
- [ ] Decide art direction (low-poly, realistic or schematic) and the floor/wall look.

## API changes (backend repo; see `DOC_FIXES.md` section C)
- [x] `busy_until` per resource is in the snapshot (API schema_version 2); `duration_s` on `start_*` events is still open.
- [ ] Add `station_open` to step results.
- [ ] Add priority flags to the `return` event.
- [x] `schema_version: 2` is on `/health`, `/sim/state`, `/sim/config`.
- [ ] Fix the documentation items in `DOC_FIXES.md` section B.

## Other
- [ ] Owner and branching rule for `Main.unity`; target demo hardware; optional replay mode.

## Specs F1-F3 (status)
- [x] Core data layer (`Core/`): codes, DTOs, `StationModel` for officials, desks, phases, messages, the new voter events, `Narrator` and `BubbleBudget`. Verified with `dotnet test tools/CoreTests` (43 tests, no Unity editor needed), including replays of `S7_demo` and `S7_full` against every recorded snapshot.
- [x] `ApiClient` calls for `inject`, `agent`, `series`, `distributions`, `validation`, `report`, and `reset` with a profile or injections. **Not compiled or run inside Unity** (no editor in the environment that wrote them): open the project once and fix anything the compiler flags.
- [ ] Scene and UI, none of it written: `OfficialView`, `MessageLayer`, `NoticeBoardView`, `IncidentLayer`, `AgentInspector`, `EventLog`, per-desk lanes, the HUD inject buttons and phase bar, the count table and PREP corner (F1 sections 3-8, F2), and the chart kit with the statistics window (F3). The pure logic behind them is ready: `Narrator` (log lines, demo captions), `BubbleBudget` (at most six bubbles, coalescing, priority), `StationModel` (officials, desks, `PhaseNow`, `NoticeBoard`, `ActiveIncidents`, `MessageLog`, `Recent`, `Exits`).
- [ ] Re-record the fixtures when the API changes: see `tools/record_fixture.py` (S7_demo seed 3, S7_full seed 2 are in `Tests/EditMode/Fixtures/`).

## Implementation of F1-F3 on screen (phases, newest last)
How these are verified: `dotnet test tools/CoreTests` (pure logic), `tools/unity_compile.sh` (the project compiles in the
installed editor, batch mode), `tools/unity_playmode.sh V2ViewTests` (S7_demo played to the end against the real API with
the new views live; any exception or error log fails it; needs the API on :5000). Screenshots: `ELECTORAL_SHOTS_DIR=dir
tools/unity_playmode.sh V2ViewTests.Screenshots` (needs a display). The views are built at runtime by `World/V2Bootstrap.cs`
(no `Main.unity` change); extra desks, podium, break area, notice board, count table, PREP pads and the retry area come from
`World/StationProps.cs` instead of `SceneBuilder`.

### Phase 1: officials, messages, notice board (F1 sections 3, 4, 6)
- [x] `Core/ViewLogic.cs` (+ `TmpSafe`): ring colors and glyphs, role tags, `Where` (official spot from events), message glyphs, board text, incident text, log filters, lane book, phase bar. Tested.
- [x] `OfficialView`, `OfficialLayer`, `MessageLayer`, `NoticeBoardView`, `StationProps`, `FxSettings`, `V2Bootstrap`.
- Manual check in the editor (Main scene, S7_demo): officials walk to desks/podium/break area, rings change color, a promotion flashes the tag, a recruited elector turns into a `TMP` official; at 1x bubbles appear over senders with a dashed arc, broadcasts pulse a ring and put a line on the board; at 60x only icons. Fatigue bars only move when a reconcile snapshot arrives (every 5 s): the events do not carry fatigue.
- Known gaps: the fixed Staff capsules of the verifier tables are still drawn next to the official; no art pass.

### Phase 2: voter effects, per-desk lanes, desks, incidents (F1 sections 5, 6, 7 in the scene)
- [x] `VoterFx` (courtesy step-aside + heart, jockey dotted trail, balk/renege thought bubble "42 > 25 min", retry and return decisions, patience bars), `DeskLayer` (label per desk with lane length, closed desks dimmed, red STOP on a blocked desk), `IncidentLayer` (cone on a booth out of service, padlock on the sealed urn, surge arrow and "+12 electores" toast), `FloatingText`, `StationView` (per-desk lanes, retry area, exit color by cause, voters waiting outside walk back).
- Manual check (S7_demo): at ~1 h a surge arrow and toast at the entrance; at ~1.5 h desk 2 shows STOP while the list stall lasts; booth cone during a booth incident; at 2 h the earthquake: padlock on the urn, officials walk out, evacuees come back one by one with a "vuelve" / "no vuelve" bubble; white voters wait in the "AFUERA" rug after `retry_leave`.
- API requests (not done by me; the frontend must not fake them): (1) `lane` on the `arrival`, `requeued` and `retry_return` events: today lanes are only known from the snapshot taken every 5 s, so a new arrival waits in the holding area by the entrance until the next snapshot (`LaneBook`); (2) `p_return` on `return` / `abandon{reason: return}` so the evacuee bubble can show "volver 0.72 → sí" (today only the outcome is shown); (3) the snapshot `incidents` field is always empty: incidents are derived from `incident` events.
- Known limits: the recruited elector is released and the official appears at the same spot (no walk from the lane to the board table); fatigue bars refresh with each reconcile snapshot; the patience bar shows the declared patience (snapshot `patience_s` / 20 min), not the remaining patience.

### Phase 3: inspector, event log, layer toggles (F1 section 8)
- [x] Core `InspectorText` (summary + decisions with inputs; recorded fixture `agents_S7_demo_seed3_t9000.json` from the real API), `AgentPicker` (click to select by screen distance, selection ring), `CameraRig.Follow`, `UI/InspectorPanel`, `UI/EventLogPanel` (chips, clickable lines), `UI/HudV2` (layer toggles + lazy creation), exit-cause counters in the left HUD panel.
- Manual check: click a voter or an official (or a log line) -> inspector at the bottom left of the scene with decisions refreshed every 2 s (needs the API); "Seguir" attaches the orbit camera, WASD or a preset detaches it; Esc deselects; chips filter the log; the toggle strip hides messages, rings, the log, camera shake; lite mode skips arcs, pulses and trails (it also switches on by itself after 2 s above 20 ms per frame).
- The evacuee's return probability (`p_return`) is visible in the inspector (rule V8 of the voter's history), not on the in-world bubble.
- Not done: the frame-time profile of F1 criterion 5 (300 voters under 16.7 ms) needs a run on the demo machine with the Profiler.

### Phase 4: control panel, phase bar, incident banner, captions, camera presets (F1 section 7, F2 sections 1, 2, 5, 6)
- [x] Core `ControlLogic.cs` (inject catalog, params, tooltips, cooldown, caption queue, notable events, speed keys, run file); `SimController` (inject queue run between steps, jump to next event, save/replay runs, `Config`); `ApiClient.Config` and `Reset` with a config; UI `PhaseBar`, `IncidentBanner` (chips, earthquake banner with resume policy and reopening countdown, red frame), `ControlPanel`, `CaptionStrip`; camera presets 1-5 (panorama, filas, mesas, mamparas/urna, escrutinio/PREP), 6 top-down, 7 orbit; keys `]` `[` `E`.
- Verified by `V2ViewTests`: the five inject buttons against the real API (each answers, all five injections are logged, played, and replayed from a saved run file). Unit tests cover params, tooltips, cooldown, captions, run file.
- Manual check: tooltips show the effect on hover; the button is disabled 2 s after a press; "Modo demo" loads S7_demo seed 3, locks scenario and seed, turns lite effects on and shows captions (max two lines, "Saltar" clears them); "Guardar corrida" writes `run_<scenario>_seed<n>.json` in `Application.persistentDataPath/runs`, "Cargar corrida" replays the newest one; the camera presets 2-5 poses were chosen from the whitebox coordinates and not tuned by eye.
- Known gaps: the quake severity chosen in the dropdown applies to the injected quake only; "Cargar corrida" takes the newest file (no file picker); the demo 5-minute caption run (F2 criterion 4) was not timed by hand.

### Phase 5: count table, acta and PREP (F2 sections 3 and 4)
- [x] Core `PostVote.cs` (`PostVoteState` fed by `StationModel.Apply`: closing, recount, counting_done, acta_signed, acta_error, prep stages and failures, prep_published; rows, status lines, station seconds), `World/CountPrepView` (ballot pile = a count of ballots, party bins with a progress bar until the tally is revealed, acta sheet filling line by line, acta token through the PREP pads with spinner, per-pad times, red bounce on `prep_failure`, CATD pad, camera glide to the count table at `closing_declared` when the camera is on the panorama), `UI/CountPrepPanel` (acta table escrutinio / acta / PREP with differences highlighted, PREP pipeline, results board with p-hat and its interval at the end; it takes the legend's place), the old end-of-day panel is shown on request ("Resumen del día").
- Secrecy (F2 criterion 3): `PostVoteTests` replays both fixtures event by event and asserts every tally is null until its event, and that no type the views read has a per-voter vote field. The API does not send partial per-party counts, so the bins show an indeterminate bar until `counting_done`.
- Manual check (S7_demo, preset key 5): at closing the camera glides to the count table, ballots grow into a pile, `recuento` shows a banner, the bins fill when the count ends, the acta sheet writes line by line, the token goes Digitalizar > Transmitir > Capturar > Publicar with elapsed times, and "PUBLICADO" pops at the end.
- Not done: the validation card beside the results board (it lives in the statistics window, phase 6); the urn "opening" animation; the escrutadores do not carry individual ballots to bins (no per-ballot data exists, by design).

### Phase 6: chart kit and statistics window (F3)
- [x] Core `ChartLogic.cs` (axes with nice and log ticks, histogram + KDE + theoretical panels, series, bars, forest and column plots as quads/polylines), `StatsLogic.cs` (tiles with "—", Little check, event and behavior rows, official log), `distributions.json` (justification per component, generated from the model's register by `tools/export_distribution_notes.py`), `State/StatsClient` (polls through the network loop), `UI/Charts/ChartGraphic` (one mesh per chart), `ChartView`, `BarsView`, `UI/StatsWindow*.cs` (six tabs, docked at 40% with the 3D viewport shrinking, or floating; remembers its tab), gallery from `StreamingAssets/figures` (`tools/copy_figures.sh`, PNGs not versioned). Key `T` or the "Estadísticas" button.
- Tested: 114 dotnet tests (geometry, panels from recorded API responses, empty states, S0, register cross-check); `V2ViewTests` fills all six tabs from the real API with no exceptions.
- NOT visually checked after the last layout fixes (window width, backdrop camera, legend swatches, y-title margin): the screenshot run was interrupted. Open the project, press T during a run, and look at every tab. The first screenshots showed the window too narrow (fixed since).
- Honest gaps: KS p-value, empirical and theoretical means, fairness ratio and the arrival profile curve are not in the API (the badge says "sin prueba KS"; the empirical mean is approximated from the histogram); the API's `uniform_int` theoretical density is all zeros, so only name and parameters are shown; the study tab (POST /sim/replications) is out of scope; clicking a series chart only pins the readout (no rewind); "Copiar PNG" uses ScreenCapture and was never run; the per-frame cost (< 2 ms) and no-allocation claims were not profiled (meshes rebuild only on new data every ~0.5 s).
