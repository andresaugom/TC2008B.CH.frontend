# Documentation fixes and API notes

Running record of things found while building the Unity client. Rule used: **the API code wins over the documents.**
Status: `[ ]` to do, `[x]` done.

## A. Fixed in this repo

- [x] `FRONTEND_SPEC.md`: rewritten for v1 against the API code (earthquake, five priority attributes, clock driver decided, metrics nullable, reset + `events?since=0`, mock server dropped, project layout, UI glyph limits, tests).
- [x] Spec said "a mock Flask server"; dropped. Real API plus recorded fixtures replace it.
- [x] Spec said `schema_version` check; the API has none. Removed from the client plan (see C.4).
- [x] Spec said a progress indicator on served voters; the API sends no service durations, so the indicator is a pulse (see C.1).
- [x] Spec said `JsonUtility` might do; it cannot parse `votes` (keys are party names) or nullable numbers. Newtonsoft is used.

## B. To fix in the API repo documents

`SIMULATION_SPEC.md` (code wins):

- [ ] **8.4 clock driver** is marked **[Open]** and 11.4 lists it as undecided. Decided: Unity calls `POST /sim/step`, 1 tick = 1 s, the server never advances time. (`README.md` and `docs/design.md` already say so.)
- [ ] **8.4 snapshot example** is missing `station_open`, `finished`, the voter flags `pregnant`, `infant`, `official`, and the counter `abandoned_earthquake`.
- [ ] **8.5 Unity** only mentions markers for seniors and mobility-limited voters; the model has five priority criteria. Also mention earthquake behaviour on screen (see `FRONTEND_SPEC.md` section 8) and drop "interpolated between logical locations" in favour of "walks toward anchors".
- [ ] **9 default configuration** is shown nested (`time:`, `voters:`, `earthquake:`); the real config is flat (`open_duration_min`, `n_voters`, `p_senior`, ..., `p_earthquake_per_minute`, `closure_minutes`, `p_return`) and `arrivals.params` is `null` by default (profile defaults apply). Either label it illustrative-only or flatten it.
- [ ] **8.4 minimum demo** (section 10) should say the earthquake is part of the demo.

`docs/data-contract.md`:

- [ ] **Metrics nulls.** Many metric values are `null` early in a run or when a group is empty (seen: `outcome_rates.abandoned`, `time_in_station_s.all.mean`, `result.p_hat` when nobody voted). The contract shows only numbers; document which fields are nullable.
- [ ] **Reset + tick 0.** `reset` returns a snapshot that can already include tick-0 arrivals (`state.seq > 0`). Those events are available only via `GET /sim/events?since=0`. Document this pattern for clients; the smoke client does the same.
- [ ] **Step result** has `clock_s`, `open`, `finished`, `seq`, `events` but not `station_open`; clients must derive it from `earthquake` / `station_reopened` events or fetch the snapshot. Say so (or add the field, C.2).
- [ ] **`return` event** carries no priority flags; a client must remember them from the voter's original `arrival`. Say so (or add the flags, C.3).
- [ ] **`invalid_document` timing in the baseline setting** (`doc_check_stage: booth`): it is emitted only when a booth becomes free for the voter at the head of the booth queue, so the voter waits in the booth queue first. The table says "from the booth queue"; add the timing.
- [ ] **Counters**: `abandoned_earthquake` counts both evacuees who never return and returnees that abandon (`abandon`, reason `return`); the table is right but the description of `abandoned` ("on arrival") should say it also includes reason `closed`.
- [ ] **`outcome_rates`** has `abandoned_earthquake` (seen in the S6 run) in addition to the three keys in the example.

## C. API suggestions (not bugs; need a decision from the backend)

1. **Service durations.** Expose `busy_until` (or `service_s`) per busy resource in the snapshot and `duration_s` on `start_*` events, so Unity can draw a real progress bar.
2. **`station_open` in step results and events**, so the HUD does not depend on having seen the `earthquake` event.
3. **Priority flags on the `return` event**, or keep the full flags in the `evacuated` event.
4. **`schema_version`** field in `/sim/config` or `/health`, with a client check, if the contract is going to be frozen.
5. **Metrics at `reveal_tally: at_close`** work as documented; the client shows "Tally not revealed" if `result.revealed` is false.

## D. Findings about the client environment

- The Unity project was created with the old Input Manager; the HUD and camera use it. If the project is ever switched to the new Input System only, `Input.*` calls throw.
- TextMeshPro essentials must be imported once (`Polling Station > Import TextMeshPro essentials`; `tools/build_unity_scene.sh` does it). The default font has no arrows, dots or combining marks.
- The API runs with Flask's dev server, bound to `127.0.0.1`; use that address, not `localhost` (may resolve to IPv6).
