# TODO

## Assets (art pass, milestone M4)
- [ ] Replace the capsule voters with person models (download character assets; import as FBX into `Assets/Models/`, rebuild the `Voter` prefab keeping the child names `Body`, `ServingRing`, `InvalidMarker`, `Badge_*`, or update `VoterView`/`SceneBuilder`).
- [ ] Optional: walk/idle animations driven by `VoterView` movement.
- [ ] Replace the table, booth and urn primitives with proper models (keep `VoterPoint`, `Indicator`, `Staff` children).
- [ ] Decide art direction (low-poly, realistic or schematic) and the floor/wall look.

## API changes (backend repo; see `DOC_FIXES.md` section C)
- [ ] Expose service durations (`busy_until` / `service_s`, `duration_s` on `start_*` events) so resources can show a real progress bar.
- [ ] Add `station_open` to step results.
- [ ] Add priority flags to the `return` event.
- [ ] Add `schema_version`.
- [ ] Fix the documentation items in `DOC_FIXES.md` section B.

## Other
- [ ] Owner and branching rule for `Main.unity`; target demo hardware; optional replay mode.
