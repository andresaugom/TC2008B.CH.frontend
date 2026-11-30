# F2. Control panel, event injection, count and PREP views, demo mode

Frontend counterpart of API specs `02` (injection, earthquake demo) and `04` (count, acta, PREP). Read `F1` and the API `00-INDEX.md` first. Closes part of rubric criterion **9**.

## 1. Control panel (left panel additions)

- **Scenario selector** (from `/sim/scenarios`, which now includes `S7_full`, `S7_demo`, `S8_calibrated`), seed field, **Reset** (existing).
- **Playback**: play/pause, speed slider (existing), **jump to next event** button (skips quiet stretches), and keyboard shortcuts (space, `]`, `[`, `E`).
- **Inject** section (enabled while not finished): buttons **Earthquake** (with severity dropdown), **Crowd surge**, **List stall**, **Booth incident**, **Official absence**. Each posts to `/sim/inject`, disables for 2 s, and shows the response in a toast. A tooltip states the model effect ("detiene la verificación 3 a 15 min").
- **Demo mode** toggle: loads `S7_demo`, locks the seed, enables lite effects and guided captions (section 5).
- **Replay**: **[Should]** save the `{scenario, seed, config, injections}` of the last run to a JSON file and a **Load run** button that resets with it (`/sim/reset` accepts `injections`).

## 2. Phase bar

A segmented bar at the top: `Instalación → Votación → Cierre → Escrutinio → Acta → PREP → Fin`, current phase highlighted, with elapsed simulated time in the phase and an animated marker. Driven by `phase` events. During `Instalación` show how many board posts are staffed (`3/4`), with the missing roles listed.

## 3. Count (escrutinio) view

On `closing_declared` and the `counting` phase:

- The camera glides to a **count table** (new anchor `{zone: count_table}`), where the urn is "opened" (`urn_opened`) and the ballots appear as a stack of paper primitives (not individual votes; the pile height is the number of ballots in the urn).
- The two escrutadores take ballots and place them into labeled **party bins**; bins fill with the progress of counting. **Secrecy rule:** the model reveals only aggregates, so the bins fill only from the aggregate progress the API reports (`counting` progress events or the final tally); until the totals are known the bins show a progress bar, not partial counts, unless `/sim/state` provides per-party partial counts.
- The secretario writes the tally on the acta (a sheet that fills line by line).
- A `recount` event shows the "recuento" banner and the ballots being returned to the table; `acta_error` flashes the acta cell.
- Show the acta as an on-screen sheet (UI panel): per-party votes, nulls, totals, discrepancy markers, signed flag.

## 4. PREP view

On `acta_signed` and the `prep` phase, a panel (or a miniature scene in a corner) shows the **PREP pipeline** as four stations: `Digitalizar → Transmitir → Capturar → Verificar/Publicar`, with the acta as a token moving through them, each station showing its elapsed time and a spinner. A failure (`prep_failure`) bounces the token back with a red flash and the attempt count; a fallback to the CATD shows an extra station. On `prep_published`, a **results board** appears: the published tally, the true tally (revealed at the end, with the difference highlighted if the acta had an error), `prep_delay_s` split by stage, and the `p̂` with its confidence interval (existing closing panel, relocated here). If a profile is loaded, show the **validation card** (`/sim/validation`) beside it (see `F3`).

## 5. Demo mode captions

When demo mode is on, a caption strip at the bottom narrates in Spanish the notable events (one line each, max 2 at a time, e.g. "Falta el presidente: el secretario asume el cargo", "Sismo: la presidencia ordena evacuar", "Se publicó el resultado en el PREP tras 47 min"), derived from the event types by a simple table; this helps the grader and the class follow the demo. Captions are skippable.

## 6. Layout and navigation

- Camera presets (keys 1 to 5): overview, queue area, desks, booths and urn, count/PREP corner; smooth transitions; free orbit stays.
- Windows: the **Statistics window** (`F3`) opens as a dockable side panel (right, 40% width) or a detachable pop-out; the legend/right panel collapses to make room.
- HUD top bar adds: phase bar, clock (simulated time, with 08:00 offset), the active incident chips.

## 7. Acceptance criteria

1. Every inject button produces its effect in the model within one `step` and the corresponding visuals; disabled when finished.
2. The phase bar always matches the last `phase` event; replaying the log from zero reaches the same phase.
3. The count and PREP views never display information that the API did not provide (no individual votes, no partial per-party counts unless exposed); a test inspects what the views read.
4. Demo mode plays `S7_demo` start to finish with captions in a 5-minute run at the default speed.
5. Closing, count and PREP scenes work with the whitebox assets.
