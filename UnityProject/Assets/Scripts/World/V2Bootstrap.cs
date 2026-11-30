using Electoral.State;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// Adds the schema_version 2 views to any scene that has a <see cref="SimController"/>, without editing the
    /// scene file: props, officials, messages, the notice board (and the layers added by later phases).
    /// The views stay empty on a schema 1 server (no officials, no events).
    /// </summary>
    public sealed class V2Bootstrap : MonoBehaviour
    {
        public static V2Bootstrap Instance { get; private set; }

        public StationProps Props { get; private set; }
        public OfficialLayer Officials { get; private set; }
        public MessageLayer Messages { get; private set; }
        public NoticeBoardView Board { get; private set; }
        public FloatingText Floating { get; private set; }
        public VoterFx VoterEffects { get; private set; }
        public DeskLayer Desks { get; private set; }
        public IncidentLayer Incidents { get; private set; }
        public AgentPicker Picker { get; private set; }
        public CountPrepView CountPrep { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded; // scenes loaded later (tests, menus)
            TryCreate();
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) => TryCreate();

        static void TryCreate()
        {
            if (Instance != null || FindFirstObjectByType<SimController>() == null) return;
            new GameObject("V2World").AddComponent<V2Bootstrap>();
        }

        void Awake()
        {
            Instance = this;
            var sim = FindFirstObjectByType<SimController>();
            var mapper = FindFirstObjectByType<LocationMapper>();
            var pool = FindFirstObjectByType<VoterPool>();
            Props = gameObject.AddComponent<StationProps>();
            Props.Build(mapper);

            var offGo = new GameObject("OfficialLayer"); offGo.transform.SetParent(transform, false);
            Officials = offGo.AddComponent<OfficialLayer>();
            Officials.Init(sim, Props, pool);

            var msgGo = new GameObject("MessageLayer"); msgGo.transform.SetParent(transform, false);
            Messages = msgGo.AddComponent<MessageLayer>();
            Messages.Init(sim, Props, pool, Officials);

            var boardGo = new GameObject("NoticeBoardView"); boardGo.transform.SetParent(transform, false);
            Board = boardGo.AddComponent<NoticeBoardView>();
            Board.Init(sim);

            var floatGo = new GameObject("FloatingText"); floatGo.transform.SetParent(transform, false);
            Floating = floatGo.AddComponent<FloatingText>(); Floating.Init(sim);
            var fxGo = new GameObject("VoterFx"); fxGo.transform.SetParent(transform, false);
            VoterEffects = fxGo.AddComponent<VoterFx>(); VoterEffects.Init(sim, pool, Props, Floating);
            var deskGo = new GameObject("DeskLayer"); deskGo.transform.SetParent(transform, false);
            Desks = deskGo.AddComponent<DeskLayer>(); Desks.Init(sim, Props);
            var incGo = new GameObject("IncidentLayer"); incGo.transform.SetParent(transform, false);
            Incidents = incGo.AddComponent<IncidentLayer>(); Incidents.Init(sim, Props, mapper, Floating);

            var pickGo = new GameObject("AgentPicker"); pickGo.transform.SetParent(transform, false);
            Picker = pickGo.AddComponent<AgentPicker>(); Picker.Init(sim, pool, Officials);

            var cpGo = new GameObject("CountPrepView"); cpGo.transform.SetParent(transform, false);
            CountPrep = cpGo.AddComponent<CountPrepView>();
            CountPrep.Init(sim, Props, FindFirstObjectByType<CameraRig>(), Floating);

            sim.RunStarted += OnRun;
            sim.SceneResync += OnRun;
        }

        void OnDestroy()
        {
            var sim = FindFirstObjectByType<SimController>();
            if (sim != null) { sim.RunStarted -= OnRun; sim.SceneResync -= OnRun; }
            if (Instance == this) Instance = null;
        }

        void OnRun()
        {
            var sim = FindFirstObjectByType<SimController>();
            if (sim != null && sim.HasRun) Props.EnsureDesks(sim.Display.Resources[Electoral.Core.Stage.Verification].Count);
        }

        void Update() { FxSettings.Tick(Time.unscaledDeltaTime); }
    }
}
