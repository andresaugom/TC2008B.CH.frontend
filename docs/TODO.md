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
