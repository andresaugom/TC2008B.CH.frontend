"""Writes StreamingAssets/distributions.json: the justification of every distribution of the model (F3 section 2.2).

Run it with the API's environment, since it imports the model's register (the same source as docs/distributions.md):

    cd ~/git/TC2008B.CH.api/model
    uv run python ~/git/TC2008B.CH.frontend/tools/export_distribution_notes.py \
        ~/git/TC2008B.CH.frontend/UnityProject/Assets/StreamingAssets/distributions.json

`panels` lists the keys of GET /sim/distributions that each component explains. `wait` and `time_in_station` are results
of the simulation, not assumed distributions, so they carry a note of their own and the tag [Resultado].
"""

import json
import sys

from electoral.register import REGISTER

PANELS = {
    "Voter arrivals (profile over the day)": ["arrival_gap"],
    "Verification service time": ["service_verif"],
    "Booth time": ["service_booth"],
    "Urn time": ["service_urn"],
    "Voter patience": ["patience"],
}


def tag(status: str) -> str:
    d, p = "D" in status, "P" in status
    return "[Datos + Provisional]" if d and p else "[Datos]" if d else "[Provisional]"


def main(out: str) -> None:
    notes = []
    for comp, dist, why, status, val, _keys in REGISTER:
        notes.append(
            {
                "key": comp, "component": comp, "distribution": dist, "justification": why,
                "status": status, "validation": val, "tag": tag(status), "panels": PANELS.get(comp, []),
            }
        )
    for key, comp, why in (
        ("wait", "Waiting time in line", "Result of the simulation: the time a voter spends in a queue emerges from arrivals, service times and the number of open desks; it is not an assumed distribution. Its shape (heavy right tail) is what the queueing model predicts."),
        ("time_in_station", "Time in the station", "Result of the simulation: waits plus service times, until the voter leaves (voted, abandoned or invalid document). It is not an assumed distribution."),
    ):
        notes.append({"key": comp, "component": comp, "distribution": "(simulation result)", "justification": why,
                      "status": "result", "validation": "n/a", "tag": "[Resultado]", "panels": [key]})
    with open(out, "w", encoding="utf-8") as f:
        json.dump(notes, f, ensure_ascii=False, indent=1)
    print(f"{len(notes)} notes -> {out}")


if __name__ == "__main__":
    main(sys.argv[1])
