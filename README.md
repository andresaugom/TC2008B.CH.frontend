# TC2008B.CH.frontend

Unity 3D client for the polling-station simulation. Spec: [`FRONTEND_SPEC.md`](FRONTEND_SPEC.md). Documentation problems found along the way: [`docs/DOC_FIXES.md`](docs/DOC_FIXES.md).

- Unity **6000.3.29f1** (Unity 6.3 LTS), project in `UnityProject/`, URP.
- The API lives in `TC2008B.CH.api` (Flask over the Mesa model).

## Run

```
cd ~/git/TC2008B.CH.api
uv run flask --app electoral_api:create_app run        # http://127.0.0.1:5000
```

Open `UnityProject/` in Unity Hub, open `Assets/Scenes/Main.unity`, press Play. The scene resets the API, starts a day at 60x and plays it. Space = play/pause, keys 1/2/3 = camera presets. Change the API address on the `App` object (`SimController`).

First time on a fresh clone: `Polling Station > Import TextMeshPro essentials` (once), then `Polling Station > Build everything` only if you want to regenerate the whitebox scene and prefabs. Both also run in batch mode: `tools/build_unity_scene.sh`.

## Tests

```
# EditMode: replay recorded API days through the model and diff every snapshot (no server needed)
Unity -batchmode -nographics -projectPath UnityProject -runTests -testPlatform EditMode -testResults /tmp/edit.xml

# PlayMode: needs the API running; a full day at 3000x, reset/pause, optional outage and screenshot tests
Unity -batchmode -nographics -projectPath UnityProject -runTests -testPlatform PlayMode -testResults /tmp/play.xml
```

Opt-in PlayMode tests: `ELECTORAL_OUTAGE_TEST=1` (kill and restart the API while it runs) and `ELECTORAL_SHOTS_DIR=<dir>` (screenshots; needs a graphics device, so no `-nographics`).

Fixtures are recorded with `tools/record_fixture.py` (see the docstring).

## Running the Core tests without Unity

`dotnet test tools/CoreTests` compiles the Unity-free `Core/` layer and runs the EditMode tests
with plain .NET (a small shim stands in for `UnityEngine.Application.dataPath`). It does not
replace the Unity test runner for anything that touches the scene.
