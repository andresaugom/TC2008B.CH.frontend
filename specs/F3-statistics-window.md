# F3. Statistics window (distributions, indicators, charts)

Frontend counterpart of API spec `05` (data) and `06` (endpoints `/sim/series`, `/sim/distributions`, `/sim/validation`, `/sim/metrics`, `/sim/report`). Closes rubric criteria **8** (quantitative indicators and charts) and **9**, and supports **5** (distributions visibly justified). Read `F1` and the API `05` first.

## 1. Idea (the "side window" the team wanted, designed)

A dockable **Statistics window** with tabs, live while the simulation runs and complete at the end. Its job is to show, for every distribution in the model, the **empirical** shape from this run against the **theoretical** density the model assumes, so the viewer sees why each distribution was chosen and whether the simulation behaves as assumed. This is the class's "density conditions, kernel density estimate over histograms" material in the interface. The same window carries the live indicators, so analysis is not confined to the end screen.

## 2. Tabs

### 2.1 Live indicators
Tiles: voters in system, in queue by stage, served, abandonment by cause, utilization per resource (bars), mean and p90 wait, throughput, open desks, active incidents, messages sent. Sparklines for queue length per stage. The estimate `p̂` and its 95% interval (forest-plot style, updating with the votes cast; honest about the interval being wide early, and nullable fields shown as "—"). Little's law check as a small badge (green within tolerance).

### 2.2 Distributions (the core)
A grid of small multiples, one per `GET /sim/distributions` key: arrival gap, wait, time in station, verification, booth and urn service times, patience. Each panel:
- **Histogram** (bars) of the empirical data from the run so far;
- **Kernel density estimate** (smooth line) from the API;
- **Theoretical density** (dashed) with its name and parameters (for example "Gamma(k = 3, θ = 1.1 min)") from the API;
- the sample size `n`, the empirical mean and the theoretical mean, and a **goodness badge** (Kolmogorov-Smirnov p-value when computed by the API; neutral "pocos datos" below n = 30).
A toggle switches the x-axis to log for heavy tails and the y-axis between density and counts. Clicking a panel enlarges it with the rationale text for that distribution (the "justification" and parameter status from `docs/distributions.md`, shipped as a small JSON in `StreamingAssets/` and keyed by component), including the **[Data] / [Placeholder]** tag. A viewer should be able to read the mechanism-based reason (CLT, memorylessness...) on screen.

Arrival panel specifics: show the arrival-count-per-30-minutes bars against the profile curve, and the gap histogram against the exponential density, so the arrival model is checkable.

### 2.3 Time series
Line charts from `GET /sim/series`: queue length per stage (with the current time marker), utilization per resource, arrivals per bin, p50 wait; incident and earthquake windows shaded; the opening delay marked. A scrubber lets the viewer hover and see the values; clicking a point jumps the playback display clock to that time if replay is available, else only highlights.

### 2.4 Events and agents
Table of random events that occurred (type, time, duration, effect size such as the voters affected), the counts of messages by kind (bar), reneges, balks, yields, jockeys, retries, recruitments, desk openings and closings, breaks per official, and the fairness ratio (priority wait over the others' wait). Official panels: busy fraction and fatigue over time.

### 2.5 Results and validation
At `done`: the final tally (true, acta, published), `p̂` with CI and z-test, the winner and tie flag, the PREP timeline, the `prep_delay_s` against the fitted real distribution if a profile exists, and the **validation card** table of API spec `03` (real vs simulated with `within_ci`), with the honest note that waits and abandonment are not validated.

### 2.6 Study (optional, [Should])
A "Run the study" button calls `POST /sim/replications` (n up to 30) and shows the replication means with 95% confidence intervals, the histogram of the replication means (CLT in action) and the convergence of `p̂`; the heavy ablation, sweep and sensitivity figures stay in the offline CLI (`results/final/`) and are shown as an **image gallery** (PNG load from `StreamingAssets/figures/`, copied by a script from the API repo's `results/final/figures`) with the caption of each finding from `docs/report.md`. This makes the cause-effect conclusions of the report visible in the app without implementing heavy computation in Unity.

## 3. Implementation notes

- **Charts in Unity.** Build a small immediate-mode chart kit on uGUI (`UI/Charts/`): `LineChart`, `BarChart`, `HistogramChart` with overlay curves, `Sparkline`, `ForestPlot`. Use `UnityEngine.UI.Extensions`-style vertex-mesh `Graphic` subclasses (one mesh per chart, no GameObject per bar) for performance; text via TMP; axes with nice ticks; colorblind-safe palette and the `dataviz` conventions (labeled axes with units, direct labels where possible, no chart junk). Alternatively evaluate an existing package, but the kit should have no paid dependency.
- **Data flow.** A `StatsClient` polls `/sim/metrics`, `/sim/series` and `/sim/distributions` every 2 s of wall time while the window is open and the sim is running (not every frame), and once more at `done`; responses are DTOs with nullable fields; stale data is acceptable. Never compute distributions in Unity; the API owns them (single source of truth, the same code as the report).
- **Interaction.** Tabs, tooltips on hover, enlarge on click, pause-on-hover optional, a **Copy chart as PNG** button saves to `Application.persistentDataPath/screenshots/` (uses `ScreenCapture` on the chart rect) so the team can put charts in the report.
- **Docking.** The window opens at 40% right width, can detach to a floating panel, and remembers its tab. The 3D scene resizes the viewport rect with it.
- **Secrecy.** Nothing here shows votes before the end of counting; the live `p̂` tile appears only if the API exposes it (it does not, under `reveal_tally: at_close`; then show "disponible al cierre" and keep only turnout-style counts).

## 4. Acceptance criteria

1. Each distribution panel renders histogram, KDE and theoretical curve from a recorded API fixture (EditMode test for the data mapping, Play Mode screenshot for the visual).
2. With fewer than 5 samples the panels show an empty-state message, not NaN or exceptions; nullable metrics render "—".
3. Chart meshes do not allocate per frame (profile and note in `docs/`); the window costs less than 2 ms per frame with all tabs visible one at a time.
4. The justification text appears for every component listed in `docs/distributions.md` (a test cross-checks the JSON keys against the API's register output).
5. The gallery lists the figures F1 to F12 when `results/final/figures` has been copied, and shows a clear note when it has not.
6. The window works with the old `S0` (no officials, no events) and shows only the available tiles.
