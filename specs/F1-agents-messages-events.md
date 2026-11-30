# F1. Showing officials, communication and events

Frontend counterpart of API specs `01` and `02` (in `TC2008B.CH.api/specs/`, read `00-INDEX.md` there first). Closes rubric criterion **9** (visualization shows agent behavior, interactions and events clearly, 20 pts) together with `F2` and `F3`. The existing `FRONTEND_SPEC.md` stays authoritative for architecture (event-driven playback, `StationModel`, display clock, reconciliation); this spec extends it. Wire formats are in `06-api-contract.md`.

## 1. Principles

1. **Everything the model decides must be visible.** A grader watching for two minutes must see agents deciding, talking, yielding, switching lanes, leaving, officials going on break, an incident, an evacuation.
2. **Event-driven, as before.** New visuals are driven by new events from the log, applied idempotently by `seq` to `StationModel`; nothing is invented client-side. Tolerate unknown events and missing fields (`schema_version` below 2 disables the new views).
3. **Readable at a glance.** Use shape and icon plus color, never color alone. Limit simultaneous bubbles (section 4).
4. **Whitebox first.** All of this works with primitives and TMP text; the art pass (Blender models) is independent and later.

## 2. Code changes (names follow the existing structure)

- `Core/Codes.cs`: new `EventKind` constants for every type in `06` §3; `VoterState.FuereReintento`; `Zone.OutsideRetry`; `OfficialState`, `DeskState`, `Phase` string constants.
- `Core/Dtos.cs`: `OfficialDto`, `DeskDto`, `NoticeBoardDto`, snapshot additions, `MessageEvent` payload; make unknown fields harmless (`MissingMemberHandling.Ignore`, already the Newtonsoft default).
- `Core/StationModel.cs`: add `Officials`, `Desks`, `NoticeBoard`, `Phase`, `ActiveIncidents`; `Apply` handles each new event idempotently; add an `OfficialRecord` and a bounded `MessageLog` (last 200) for the inspector and the log panel.
- `World/OfficialView.cs` (new): the official avatar and its states.
- `World/MessageLayer.cs` (new): message bubbles and links.
- `World/NoticeBoardView.cs` (new): the board with the posted wait estimates.
- `World/IncidentLayer.cs` (new): incident markers and banners.
- `UI/AgentInspector.cs` (new), `UI/EventLog.cs` (new). `UI/Hud.cs`: add the toggles of section 8.
- `SceneBuilder`: add the desk stations per `DeskDto` (up to six), the officials' spots, the notice board, the break area, the retry area outside, the count table and the PREP corner (the last two in `F2`).

## 3. Officials

- One avatar per official (distinct from voters: a vest/colored cap in the whitebox; a capsule with a taller body is enough), with a floating name tag showing the role abbreviation (`PRES`, `SEC`, `ESC1`, `ESC2`, `SUP1..3`, `TMP`).
- A **state ring** under the avatar: green `LIBRE`/`INSTALANDO`, blue `ATENDIENDO`, yellow `DESCANSO`, orange `TRASLADO`, red `INCIDENTE`, grey `AUSENTE`/`LLEGANDO`/`EVACUADO`. State changes tween (walk to the post, using `LocationMapper` anchors extended with `{zone: break|coordination|count_table|prep, index}`).
- A thin **fatigue bar** above the head.
- **Promotions** (`official_state` with a new role): a short flash and the name tag updates; a temporary (recruited) official keeps the tag `TMP` and the voter's avatar color for a moment before changing into the official look.
- The presidente stands at the coordination spot and walks to desks or booths for incidents; the secretario writes at the desk table, with the nominal list prop in the whitebox.

## 4. Messages (the visible "communication")

- On `message` events, draw a **speech bubble** over the sender (icon plus 2-3 words, localized: "¿Pausa?", "Ayuda", "Cedo el paso", "Se necesita escrutador", "¡Evacuar!") and a short **dashed arc** to the receiver, fading in 1.5 s of display time. Broadcasts (`*`) draw a ring pulsing outward from the sender and a banner on the notice board.
- Budget: at most 6 bubbles alive; coalesce repeated messages of the same kind from the same sender; priority order: `EVACUATE`, `INCIDENT_REPORT`, `REQUEST_HELP`, `RECRUIT_CALL`, `YIELD_*`, `REQUEST_BREAK`, `ANNOUNCE_WAIT`.
- Message kinds map to a small icon set (whitebox: Unicode glyphs in TMP, or simple primitives).
- A **message counter** by kind in the stats window (`F3`) and the log panel.

## 5. Voter behavior visuals

- **Courtesy** (`yield`): the yielder steps aside, the priority voter steps forward, with a small "heart/arrow" icon; positions swap in the lane.
- **Jockeying** (`jockey`): the voter walks across to the other lane's tail, with a dotted trail for 1 s.
- **Balk / renege** (`balk`, `renege`): a quick "thought bubble" showing the perceived estimate versus the patience ("42 > 25 min") then the existing abandonment walk-off; color-coded exit (balk vs renege vs closed vs evacuation) so the cause is readable. A cumulative exit-reason counter in the HUD.
- **Retry** (`retry_leave`): the voter walks to the outside waiting area and idles with a clock icon; `retry_return` brings it back.
- **Priority** attributes keep their existing markers; add the patience as a thin bar beneath the voter, visible only when the voter is selected or in "show patience" mode, to avoid clutter.
- **Recruitment** (`recruit`): the elector walks from the lane to the board table, votes at once and gets the vest.

## 6. Per-desk lanes and the notice board

With `per_desk` snapshots, draw one lane per desk (up to six), anchored at the desk, lane length visible. A closed desk is dimmed with a sign; a blocked desk shows a red stop sign (`list_stall`). The **notice board** shows `Espera estimada: verificación X min, mampara Y min, urna Z min` with the age of the information, the open-desks count, and a tiny trend arrow; voters glance at it (a short head-turn animation, optional).

## 7. Incidents and the earthquake

- `incident {kind}`: a banner at the top center with the cause and a countdown of its duration (display time), an icon over the affected resource (stall: stop sign over the desks; booth: cone over the booth; earthquake: see below), cleared on `incident_resolved`. A **surge** shows an arrow at the entrance and a "+12 electores" toast, and the group walking in together.
- The existing earthquake visuals are kept, upgraded: camera shake (short, optional toggle), a red vignette during closure, the officials' evacuation walk, the `urn_sealed` lock icon, the countdown to reopening, and, on reopening, the officials returning one by one and desks reopening in turn. Evacuees outside show their **return decision** (a small bubble with the probability and the outcome, "volver 0.72 → sí") so the decision is visible, as the rubric asks for adaptation of decisions. The resume policy is displayed in the banner (`reinicio` or `continuar etapa`).
- **Manual trigger**: buttons in the control panel (`F2`) call `POST /sim/inject`.

## 8. Inspector and log

- **Agent inspector**: click a voter or an official; show state, role/attributes, patience/civic band, fatigue, and the last decisions with their perceived inputs (from `GET /sim/agent/{kind}/{id}`; refresh every 2 s while open). The selection ring follows the agent. A "follow" button attaches the camera.
- **Event log panel** (collapsible, bottom right): the last 100 events in plain language (Spanish, with the model tick as clock time), filterable by chips: voters, officials, messages, incidents, PREP. Clicking a line focuses the actors.
- **Layer toggles** in the HUD: messages, patience bars, lane labels, trails, state rings, the log.

## 9. Performance and robustness

- Pool bubbles, rings and arcs (no per-event allocation in steady state); cap simultaneous animations; skip decorative effects if the frame time exceeds 20 ms for 2 s (automatic "lite mode", with a toggle).
- At high playback speeds, effects shorten and coalesce; at 60x or more only icons over agents and the counters stay.
- Reconciliation against snapshots (existing) must include officials, desks and phase; on mismatch rebuild as today.

## 10. Acceptance criteria (verified in Play Mode with a recorded fixture, plus EditMode tests for the model)

1. EditMode tests: `StationModel.Apply` for each new event is idempotent and reconstructs the snapshot (use the fixtures re-recorded from `S7_full`, `S7_demo`); unknown events are ignored.
2. A recorded `S7_demo` run plays to the end without exceptions, with no missing references in the log.
3. In a 5-minute playback the viewer sees at least: an official absence and promotion, a recruitment, a message bubble of at least six kinds, a yield, a jockey, a renege, a break, a list stall, a surge, an earthquake with returns and decisions, the count and the PREP timeline.
4. The inspector shows decision history for a voter and an official.
5. Frame time stays under 16.7 ms with 300 voters on the demo machine (profile and record the result in `docs/`), or lite mode engages.
6. The old `S0` still plays with no new elements.
