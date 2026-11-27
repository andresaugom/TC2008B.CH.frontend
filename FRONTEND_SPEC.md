# Frontend Specification: Unity 3D Visualization (v1)

The Unity client of the polling-station simulation. It extends section 8.5 of `SIMULATION_SPEC.md`; the API it consumes is documented in the API repo (`docs/data-contract.md`), and **where this spec and the API code disagree, the code wins** (differences found are logged in `docs/DOC_FIXES.md`).

Status tags: **[Decided]** (settled, either by the course/teacher, the API, or the team), **[Implemented]** (exists in `UnityProject/` and is tested), **[Open]**.

## 1. Purpose

Render the simulation live as a 3D scene so that a viewer can follow every voter through the station, read the queues and resource states at a glance, control the speed of the run, see the earthquake evacuation, and read the end-of-day result. The frontend is a pure view: it never decides outcomes, it only displays state and events received from the API.

## 2. Principles

1. **The API is the single source of truth.** Unity never invents state. If a message is missing, the scene shows nothing new rather than guessing.
2. **Contract first.** The wire format is `docs/data-contract.md` of the API repo. The client is tested offline against JSON recorded from the real API (`tools/record_fixture.py`), so the contract is exercised without a server.
3. **Event-driven animation.** Animations are triggered by events with simulation timestamps (`seq`, `t`), not by comparing snapshots, so nothing is lost when playback is fast or bursty.
4. **Layout lives in the scene, not in code.** Queue lanes and resource positions are objects in the scene; code maps logical locations to them.
5. **No individual votes on screen.** Ballot secrecy: the API never sends a vote; only the tally appears, once the station is finished.

## 3. Technical baseline

| Item | Choice | Status |
|---|---|---|
| Engine | Unity 6.3 LTS, **6000.3.29f1**, same version on every team machine | [Decided] |
| Render pipeline | URP 17.3 (pipeline asset created by the scene builder) | [Implemented] |
| UI | uGUI + TextMeshPro, built from code at runtime (`UI/UiKit.cs`); only glyphs in the default TMP font are used | [Implemented] |
| Input | legacy Input Manager (`ProjectSettings` active input handler = old) | [Implemented] |
| HTTP | `UnityWebRequest` in coroutines (`Api/ApiClient.cs`) | [Implemented] |
| JSON | Newtonsoft (`com.unity.nuget.newtonsoft-json`): needed for dictionary-shaped payloads (`votes` keyed by party, `queues`, `utilization`) and nullable numbers | [Implemented] |
| Voter movement | straight walks toward anchor targets with look-at; no NavMesh | [Implemented] |
| 3D assets | whitebox primitives now; Blender → FBX/OBJ later, as in the course slide | [Decided by slide] |
| Tests | Unity Test Framework: EditMode (parsing, model, buffer, clock) and PlayMode (full day against a live API) | [Implemented] |

Why no NavMesh: the layout is fixed and controlled, 200 agents is small, and queues need exact slot positions, which NavMesh avoidance does not give.

## 4. The API in one page (what the client relies on)

- **One simulation per server; the client owns the clock.** `POST /sim/step {ticks}` advances `ticks` simulated seconds (1 tick = 1 s) and returns the events produced. The server never advances by itself. **[Decided]**
- `POST /sim/reset {scenario?, config?, seed?}` replaces the simulation and returns `{scenario, seed, config, state}`. The `state` snapshot is at tick 0 and **may already contain arrivals**; their events are only available through `GET /sim/events?since=0`, so the client fetches them right after a reset.
- `GET /sim/events?since=<seq>` returns every event with `seq > since`. `seq` is gapless, starting at 1, so a client can always catch up.
- `GET /sim/state` is a full snapshot (queues as voter-id lists head first, resources `idle|busy` with their voter, voters inside the station with `{zone, index}`, counters, flags `open`, `station_open`, `finished`, and the `seq` it corresponds to).
- `GET /sim/metrics` is valid at any time and final once `finished`. Statistics that do not exist yet are `null` (e.g. a mean over zero voters), so every metric is nullable client-side.
- `GET /sim/scenarios` lists scenario names (`S0_baseline`, `S1_flat_day`, `S2_midday_peak`, `S3_opening_rush`, `S4_beta_profile`, `S6_earthquake`); `GET /sim/config` echoes the active config.
- Times are integer simulated seconds since opening. Voter ids start at 1, resource ids at 0.

## 5. Scene layout [Implemented]

Everything is placed in `Main.unity` by `Electoral.EditorTools.SceneBuilder` and can then be moved by hand:

- **`ZoneAnchor` Entrance / Exit**: spawn point and exit. Voters arriving on the same tick are spawned one behind the other in admission order (`collision_resolved`).
- **`Lane` ×3** (verification, booth, urn): the transform is the head slot, `forward` points to the back of the line; slots are generated at `spacing` and wrap into extra rows after `slotsPerRow`. Gizmos show the slots in the editor.
- **`ResourceView`** (stage + index): 3 verifier tables (voter point plus a staff agent), 2 booths, 1 urn. Each shows idle/busy by color; a busy resource pulses (the API does not send service durations, so the indicator is indeterminate).
- Camera presets: overview (default), top-down, free orbit (right-drag, wheel, WASD). Keys 1, 2, 3.

`LocationMapper` converts the API's logical location `{zone, index}` into a world position. Zones: `queue_verification`, `verifier`, `queue_booth`, `booth`, `queue_urn`, `urn`; `index` is the queue position (0 = head) for queue zones and the resource id for resource zones.

The station counts (3 verifiers, 2 booths, 1 urn) come from the config; resources beyond what the scene contains map to the lane head.

## 6. Visual language [Implemented]

| Voter state | Visual |
|---|---|
| `EN_CAMINO`, `EVACUADO` | not in the scene |
| `ESPERANDO_VERIFICACION` / `ESPERANDO_MAMPARA` / `ESPERANDO_URNA` | standing in a lane slot, light blue / lilac / light teal |
| `VERIFICANDO`, `EN_MAMPARA`, `EN_URNA` | at the resource point, saturated blue / violet / teal, with a rotating ring |
| `FINALIZADO` | green, walks to the exit and despawns |
| `ABANDONO` | red, turns and walks to the exit |
| `DOCUMENTO_INVALIDO` | orange with a marker above the head; pauses where it was (the booth lane), then walks to the exit |
| evacuated (`evacuated` event) | grey while walking out; if it returns (`return` event) it spawns again at the entrance with the same attributes |
| `ABANDONO_SISMO` | dark grey, walks to the exit |

Priority attributes are small colored cubes above the head: senior (yellow), mobility limited (cyan), pregnant (pink), with infant (white), polling official (dark). A voter can carry several. Verifier staff agents show idle/busy. The legend is part of the HUD. Final art style is **[Open]**. The voters are capsules for now; replacing them with person models is a documented TODO (`docs/TODO.md`).

## 7. Data flow and time [Implemented]

```
API --step/events--> ingest StationModel + EventBuffer --(display clock)--> display StationModel --> views + HUD
        \--state-->  reconcile (diff against snapshots)
```

1. `ApiClient` talks to the Flask API. `SimController` runs one request at a time (a 10 Hz network loop).
2. **Clock driver: Unity.** Every network tick the controller asks for just enough ticks to keep the server `leadSeconds` (1 real second) ahead of the display clock: `StepPlanner.TicksToRequest`. Pausing stops stepping once the lead is built.
3. **Display clock** advances by real time × speed (1×, 10×, 60×, 300× in the UI) and never passes the server clock. Events are applied to the display model when the clock passes their `t`. Pausing freezes it.
4. `StationModel` (pure C#, no Unity types) rebuilds the station from events: queues, resource occupants, voters inside, counters, `open`, `station_open`. It is idempotent per `seq` and can load a snapshot.
5. `VoterPool` spawns a voter on `arrival`/`return` and recycles it when it has left. `StationView` relays out all voters from the display model after each event.
6. **Reconciliation.** Every 5 s the controller fetches `/sim/state` and diffs it against the ingest model (same `seq`), and queues the snapshot so the display model is diffed when it reaches that `seq`. A mismatch is counted, shown in the HUD, and repaired by loading the snapshot and rebuilding the scene.
7. **Connection loss.** Any network error sets the connection banner and retries `/health` every 2 s. On recovery: if the server has no simulation (HTTP 409, e.g. it restarted) a new run with the same scenario and seed is started; if the run is older than ours, state is reloaded from the snapshot; otherwise missed events are replayed with `events?since=`.

Because the API computes everything, `ABANDONO` etc. need no inference: terminal states come from events (`abandon`, `invalid_document`, `exit`, `evacuated`).

## 8. Earthquake [Implemented]

One earthquake per run at most (scenario `S6_earthquake`, or any config with `p_earthquake_per_minute > 0`). The sequence of events is `earthquake` (with `affected_voters`), one `evacuated` per affected voter (`will_return`), `station_reopened` after `closure_minutes`, then `return` for each returning evacuee 1–5 minutes later, who queue again unless an `abandon` with reason `return` follows.

Client behaviour: on `earthquake` the camera shakes and the HUD shows an "EARTHQUAKE - station evacuated" banner until `station_reopened`; queues and resources empty; evacuees walk to the exit; returning voters re-enter at the entrance. While the station is closed, arrivals are turned away (`abandon`, reason `closed`) and they walk back out. Counters `abandoned_earthquake` ("Left after quake") include evacuees who never return and returnees who then abandon. A run is `finished` only after the last evacuee has come back or left.

## 9. UI [Implemented]

- **Top bar:** time of day (opening assumed at 08:00, placeholder), run state (running/paused/closed), play/pause (also Space), speed buttons, scenario, seed and simulated time.
- **Left panel:** queue length per stage, resource busy/idle, utilization per stage (server value, refreshed every 2 s), counters (arrived of total, in station, voted, abandoned, invalid document, left after earthquake).
- **Right panel:** legend of state colors and priority markers, reconciliation counters (checks, mismatches, last mismatch) and the event buffer size.
- **Bottom bar:** scenario selector (`<` `>` over `/sim/scenarios`), seed field (empty = random), Reset, camera presets.
- **Banner:** "API unreachable - retrying..." or the earthquake banner.
- **Closing panel** (when the display has played the whole day and the final metrics arrived): tally per party, p-hat with its 95% interval, z and p-value and the winner (or tie), time in station (voted / everyone), overrun, outcome counts and rates, per-stage max queue, mean queue and utilization, throughput. "New run" starts the same scenario with a new seed. Optional arrival histogram with kernel density **[Extension]**.

Only characters of the default TMP font are used (no arrows, dots or combining marks), otherwise TMP logs a warning per refresh.

## 10. Project structure and conventions

```
UnityProject/
  Assets/
    Scripts/
      Core/    DTOs, codes, StationModel, EventBuffer, DisplayClock, StepPlanner   (no UnityEngine; asmdef Electoral.Core)
      Api/     ApiClient
      State/   SimController
      World/   Lane, ZoneAnchor, ResourceView, LocationMapper, VoterView, VoterPool, StationView, CameraRig, VisualStyle
      UI/      UiKit, Hud, ClosingPanel
    Editor/    SceneBuilder (URP asset, materials, prefabs, Main.unity)
    Scenes/    Main.unity
    Prefabs/   Voter, VerifierTable, Booth, Urn
    Models/    FBX/OBJ from Blender (empty for now)
    Tests/     EditMode (+ recorded fixtures), PlayMode
tools/
  record_fixture.py        records a full day from the API into a JSON fixture
  build_unity_scene.sh     regenerates the whitebox scene in batch mode
```

Version control: commit `.meta` files; ignore `Library/`, `Temp/`, `Logs/`, `obj/`, `UserSettings/`; use prefabs for everything reusable. Scene files are YAML and merge badly, so one person edits `Main.unity` at a time **[Open: owner and branching rule]**. One assembly definition per script folder keeps compile times low.

## 11. Development workflow

1. Record fixtures from the real API (`tools/record_fixture.py`), including the earthquake scenario, abandonment and the saturated urn (`S0_baseline`).
2. EditMode tests replay each fixture through `StationModel` and diff it against every recorded `/sim/state` snapshot, check the buffer, clock and step planner.
3. Run the real API locally (`uv run flask --app electoral_api:create_app run` in the API repo) and press Play in `Main.unity`.
4. PlayMode tests drive the scene against the live API: a full day at 3000× must end in the closing panel with zero reconciliation mismatches and the display counters equal to the final metrics; reset and pause must work mid-run; an opt-in test (`ELECTORAL_OUTAGE_TEST=1`) checks that killing and restarting the API shows the banner and recovers.
5. A mock server is **not needed**: the real API is deterministic (seed) and already exists. Fixtures cover offline work.

Regenerate the scene after changing layout code: menu `Polling Station > Build everything`, or `tools/build_unity_scene.sh`.

## 12. Milestones

1. **M0 Contract:** data contract documented in the API repo; fixtures recorded. *Done.*
2. **M1 Skeleton:** Unity project, `ApiClient`, `StationModel`, counters on screen. *Done.*
3. **M2 Whitebox scene:** layout with primitives, voters through all stages, queues correct, earthquake. *Done (needs visual review in the editor).*
4. **M3 Full HUD and controls:** speed, pause, reset, legend, closing panel. *Done.*
5. **M4 Art pass (TODO, see `docs/TODO.md`):** Blender models, materials, lighting, animations.
6. **M5 Polish and demo:** demo script, performance on the target machine, optional replay mode and histogram.

## 13. Acceptance criteria for the demo

- A full day runs from reset to the closing panel without manual intervention (PlayMode test).
- Every queue length and counter on screen matches `/sim/state` at the same `seq` (reconciliation, PlayMode test checks zero mismatches).
- Pause, speed change and reset work at any moment.
- Killing and restarting the API shows the banner and recovers.
- Runs smoothly with 200 voters on the demo machine **[Open: define the target hardware]**.

## 14. Open decisions

1. Art direction: low-poly, realistic or schematic; who models in Blender; character source.
2. Who owns `Main.unity`, and the branching rule.
3. Demo setup: one machine running Flask and Unity together (assumed) or two (the API binds to localhost only and has no CORS/auth).
4. Whether a recorded replay mode is wanted as a fallback for the live demo.
5. Target hardware for the performance criterion.
6. Whether the API should expose service durations (`busy_until`) so resources can show a determinate progress bar, and add `station_open` and attributes to more messages (see `docs/DOC_FIXES.md`, "API suggestions").
