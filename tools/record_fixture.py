"""Records a full simulated day from the API into a JSON fixture for the Unity EditMode tests.

Usage (from the API repo, so its virtualenv and the model are available):

    cd ~/git/TC2008B.CH.api
    uv run python ~/git/TC2008B.CH.frontend/tools/record_fixture.py S6_earthquake 3 \
        ~/git/TC2008B.CH.frontend/UnityProject/Assets/Tests/EditMode/Fixtures/S6_earthquake_seed3.json

The fixture holds the reset response and, every STEP ticks, the step result (events) plus the
/sim/state snapshot taken right after it, so a test can replay events and diff against snapshots.
"""

import json
import sys

from electoral_api import create_app

STEP = 300


def main(scenario: str, seed: int, out: str) -> None:
    client = create_app().test_client()
    reset = client.post("/sim/reset", json={"scenario": scenario, "seed": seed}).get_json()
    steps = []
    while True:
        result = client.post("/sim/step", json={"ticks": STEP}).get_json()
        steps.append({"result": result, "snapshot": client.get("/sim/state").get_json()})
        if result["finished"]:
            break
    fixture = {
        "reset": reset,
        "all_events": client.get("/sim/events?since=0").get_json(),
        "steps": steps,
        "metrics": client.get("/sim/metrics").get_json(),
    }
    with open(out, "w") as f:
        json.dump(fixture, f)
    kinds = sorted({e["type"] for e in fixture["all_events"]["events"]})
    print(f"{out}: {len(steps)} steps, {fixture['all_events']['seq']} events, types={kinds}")


if __name__ == "__main__":
    main(sys.argv[1], int(sys.argv[2]), sys.argv[3])
