# Frontend Specification: Unity 3D Visualization (draft v0)

Draft for the Unity client of the polling-station simulation. It extends section 8.5 of `SIMULATION_SPEC.md`, and the API it consumes is defined in section 8.4 there. Statuses: **[Decided]**, **[Proposed]**, **[Open]**. Nothing here is decided by the teacher; the architecture is the team's choice.

## 1. Purpose

Render the simulation live as a 3D scene so that a viewer can follow every voter through the station, read the queues and resource states at a glance, control the speed of the run, and see the end-of-day result. The frontend is a pure view: it never decides outcomes, it only displays state and events received from the API.

## 2. Principles

1. **The API is the single source of truth.** Unity never invents state. If a message is missing, the scene shows nothing new rather than guessing.
2. **Contract first.** The JSON schema is frozen before the Unity client is written, and the client is developed against a mock server (section 9) so it does not depend on the Mesa model being finished.
3. **Event-driven animation.** Animations are triggered by events with simulation timestamps, not by comparing snapshots, so nothing is lost when polling is slow or bursty.
4. **Layout lives in the scene, not in code.** Positions of queues and stations are anchor Transforms placed in the scene; code maps logical locations to anchors.
5. **No individual votes on screen.** Ballot secrecy: only aggregate tallies, shown at closing by default.

## 3. Technical baseline

| Item | Choice | Status |
|---|---|---|
| Engine | current Unity LTS; the same version on every team machine | [Open: confirm version and team OS] |
| Render pipeline | URP | [Proposed] |
| UI | uGUI + TextMeshPro (simple, well documented) | [Proposed] |
| HTTP | `UnityWebRequest` in coroutines or async | [Proposed] |
| JSON | Newtonsoft (`com.unity.nuget.newtonsoft-json`) if the schema uses dictionaries or polymorphic events; otherwise `JsonUtility` with DTO classes | [Proposed] |
| Voter movement | waypoint paths along lane anchors with simple steering; no NavMesh | [Proposed] |
| 3D assets | Blender → FBX/OBJ, as in the course slide; primitives as placeholders until assets exist | [Decided by slide] |
| Tests | Unity Test Framework (EditMode for parsing and mapping, PlayMode for scene smoke tests) | [Proposed] |

Why waypoints and no NavMesh: the layout is fixed and controlled, 200 agents is small, and queues need exact slot positions, which NavMesh avoidance does not give. NavMesh would add baking and tuning for no visible benefit here.

## 4. Scene layout

Zones, each with anchor Transforms:

- **Entrance** (spawn point) and **exit**.
- **Verification queue lane** with N slot anchors, feeding **three verifier tables** (one anchor each for staff and voter).
- **Booth queue lane** feeding **two booths**.
- **Urn queue lane** feeding the **urn**.
- Camera presets: overview (default), top-down, and a free orbit camera.

Slot anchors are generated along each lane at a configurable spacing. The `LocationMapper` converts the API's logical location `{zone, index}` to an anchor and slot position.

## 5. Visual language

| Simulation state | Visual |
|---|---|
| `EN_CAMINO` | not shown, or walking in from the entrance |
| `ESPERANDO_*` | standing in the lane slot of that queue |
| `VERIFICANDO`, `EN_MAMPARA`, `EN_URNA` | at the resource anchor, with a progress indicator |
| `FINALIZADO` | walks to the exit and despawns |
| `ABANDONO` | turns and walks to the exit with a distinct color |
| `DOCUMENTO_INVALIDO` | stops at the booth lane, marker, then walks to the exit |

Seniors and mobility-limited voters carry distinct markers (for example a cane icon or ring color). Verifier agents show idle/busy. A voter's color encodes state; a legend is part of the HUD. Final colors and art style are **[Open]**.

## 6. Data flow and time

1. A `ApiClient` talks to the Flask API: `POST /sim/reset`, `POST /sim/step`, `GET /sim/state`, `GET /sim/events?since=seq`, `GET /sim/metrics`, `GET /sim/config`.
2. A `StateManager` holds the latest snapshot, the last processed event `seq`, and an event buffer ordered by simulation time.
3. A **display clock** advances with real time times the speed factor and lags the server clock by a small buffer (for example 1 real second). Events are played when the display clock passes their timestamp. This absorbs network jitter and makes playback smooth at any polling rate.
4. A `VoterPool` spawns a voter GameObject on `arrival` and recycles it on `exit` or `abandon`.
5. Snapshots are used to **reconcile**: on connect, on reset, and periodically, the scene is checked against the snapshot and corrected, so a missed event cannot leave the scene permanently wrong.

Clock driver (who calls `POST /sim/step`): proposed default is Unity, advancing the simulation by `speed × deltaTime` seconds accumulated per network tick (for example 10 Hz). This is deterministic and needs no threads on the server. **[Open: team decision, shared with the backend]**

## 7. UI

- **Top bar:** simulated time of day, run state (running/paused/closed), speed selector (for example 1×, 10×, 60×, 300×), scenario and seed.
- **Left panel:** queue length per stage, resource states, utilization.
- **Counters:** arrived, voted, abandoned, invalid document, in station.
- **Controls:** play/pause, speed, reset (scenario and seed), camera presets.
- **Legend:** state colors and priority markers.
- **Closing panel:** tally for A and B, p̂ with its 95% confidence interval, mean time in station, overrun, outcome rates. Optional: arrival histogram with kernel density estimate **[Extension]**.
- **Connection banner:** shown if the API is unreachable, with automatic retry.

## 8. Project structure and conventions

```
UnityProject/
  Assets/
    Scripts/
      Api/        ApiClient, DTOs, schema version check
      State/      StateManager, EventBuffer, DisplayClock
      World/      LocationMapper, VoterPool, VoterView, ResourceView
      UI/         Hud, Controls, ClosingPanel
    Scenes/       Main.unity (single owner at a time), Mock.unity
    Prefabs/      Voter, VerifierTable, Booth, Urn
    Models/       FBX/OBJ from Blender
    Tests/        EditMode, PlayMode
```

Version control: commit `.meta` files; ignore `Library/`, `Temp/`, `Logs/`, `obj/`; use prefabs for everything reusable. Scene files are YAML and merge badly, so one person edits a given scene at a time. Use assembly definitions per folder to keep compile times low.

## 9. Development workflow

1. Freeze the JSON schema (state, events, metrics, config) as a JSON Schema or OpenAPI file in the repo, with a `schema_version` field.
2. Build a **mock server** (small Flask app) that serves recorded or scripted runs, including edge cases: collisions, abandonment bursts, a saturated urn, a long idle period, connection drops.
3. Develop the Unity client against the mock. Write parsing and mapping tests from the recorded JSON.
4. Switch to the real Mesa API when ready; the contract does not change.
5. Integration test: a scripted full day at 300× completes with no scene/snapshot mismatch.

## 10. Milestones

1. **M0 Contract:** schema frozen, mock server running.
2. **M1 Skeleton:** Unity project, `ApiClient`, `StateManager`, counters on screen from the mock.
3. **M2 Whitebox scene:** layout with primitives, voters move through all stages, queues correct.
4. **M3 Full HUD and controls:** speed, pause, reset, legend, closing panel.
5. **M4 Art pass:** Blender models, materials, lighting, animations.
6. **M5 Integration and polish:** real API, reconciliation, error handling, demo script.

## 11. Acceptance criteria for the demo

- A full day runs from reset to the closing panel without manual intervention.
- Every queue length and counter on screen matches `/sim/state` at all times (reconciliation test).
- Pause, speed change and reset work at any moment.
- Killing and restarting the API shows the banner and recovers.
- Runs smoothly with 200 voters on the demo machine **[Open: define the target hardware]**.

## 12. Open decisions

1. Unity version, render pipeline and the team's operating systems.
2. Clock driver: Unity-driven stepping or server-driven polling.
3. Art direction: low-poly style, realistic, or schematic; who models in Blender; character source.
4. Whether positions are only logical (proposed) or the Mesa model also uses a spatial grid.
5. Who owns the Unity scene file, and the branching rule.
6. Demo setup: single machine running Mesa and Unity together, or two machines.
7. Whether a recorded replay mode is wanted as a fallback for the live demo.
