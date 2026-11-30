using Electoral.Core;
using Electoral.State;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Electoral.World
{
    /// <summary>Keys 1-5 of F2 section 6 are Overview, QueueArea, Desks, BoothsUrn, CountPrep; 6 is top-down, 7 the free orbit.</summary>
    public enum CameraPreset { Overview, TopDown, Orbit, QueueArea, Desks, BoothsUrn, CountPrep }

    /// <summary>Camera presets (overview, top-down) and a free orbit camera. Legacy Input Manager.</summary>
    public sealed class CameraRig : MonoBehaviour
    {
        [SerializeField] Camera cam;
        [SerializeField] Transform overviewPose;
        [SerializeField] Transform topDownPose;
        [SerializeField] Vector3 orbitPivot = new Vector3(2f, 0f, 0f);
        [SerializeField] float transitionSpeed = 4f;

        public CameraPreset Preset { get; private set; } = CameraPreset.Overview;

        float yaw = 20f, pitch = 35f, distance = 32f;
        Vector3 pivot;
        float shake;
        SimController sim;

        void Awake()
        {
            if (cam == null) cam = Camera.main;
            pivot = orbitPivot;
        }

        void Start()
        {
            sim = FindFirstObjectByType<SimController>();
            if (sim != null) sim.DisplayEvent += OnEvent;
            Snap(overviewPose);
        }

        void OnDestroy() { if (sim != null) sim.DisplayEvent -= OnEvent; }

        void OnEvent(SimEvent e) { if (e.type == EventKind.Earthquake && FxSettings.Shake) shake = 2.5f; }

        Transform follow;
        public bool Following => follow != null;

        /// <summary>Orbit camera attached to a moving target (the inspector's "follow" button). Moving the pivot or picking a preset detaches it.</summary>
        public void Follow(Transform target)
        {
            SetPreset(CameraPreset.Orbit);
            follow = target;
        }

        public void SetPreset(CameraPreset p)
        {
            follow = null;
            if (p == CameraPreset.Orbit && Preset != CameraPreset.Orbit)
            {
                // continue from where the camera is now
                var d = smoothPos - pivot;
                distance = Mathf.Max(5f, d.magnitude);
                yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                pitch = Mathf.Asin(Mathf.Clamp(d.y / distance, -1f, 1f)) * Mathf.Rad2Deg;
            }
            Preset = p;
        }

        /// <summary>Preset poses computed from the station layout (SceneBuilder / StationProps coordinates): where to stand, what to look at.</summary>
        static readonly (Vector3 pos, Vector3 look)[] Fixed =
        {
            (new Vector3(-14f, 15f, -19f), new Vector3(-14f, 0f, 1f)),   // QueueArea
            (new Vector3(-2f, 12f, -16f), new Vector3(-7f, 0f, 0f)),     // Desks
            (new Vector3(13f, 14f, -18f), new Vector3(13f, 0f, 0f)),     // BoothsUrn
            (new Vector3(14f, 11f, -22f), new Vector3(15f, 0f, -8f)),    // CountPrep
        };

        static bool TryFixedPose(CameraPreset p, out Vector3 pos, out Quaternion rot)
        {
            int i = p - CameraPreset.QueueArea;
            if (i < 0 || i >= Fixed.Length) { pos = default; rot = default; return false; }
            pos = Fixed[i].pos;
            rot = Quaternion.LookRotation(Fixed[i].look - pos, Vector3.up);
            return true;
        }

        Vector3 smoothPos;
        Quaternion smoothRot = Quaternion.identity;

        void Snap(Transform pose)
        {
            if (pose == null) return;
            smoothPos = pose.position; smoothRot = pose.rotation;
            cam.transform.SetPositionAndRotation(smoothPos, smoothRot);
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) SetPreset(CameraPreset.Overview);
            if (Input.GetKeyDown(KeyCode.Alpha2)) SetPreset(CameraPreset.QueueArea);
            if (Input.GetKeyDown(KeyCode.Alpha3)) SetPreset(CameraPreset.Desks);
            if (Input.GetKeyDown(KeyCode.Alpha4)) SetPreset(CameraPreset.BoothsUrn);
            if (Input.GetKeyDown(KeyCode.Alpha5)) SetPreset(CameraPreset.CountPrep);
            if (Input.GetKeyDown(KeyCode.Alpha6)) SetPreset(CameraPreset.TopDown);
            if (Input.GetKeyDown(KeyCode.Alpha7)) SetPreset(CameraPreset.Orbit);

            Vector3 pos; Quaternion rot;
            if (Preset == CameraPreset.Orbit)
            {
                bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                if (!overUi)
                {
                    if (Input.GetMouseButton(1))
                    {
                        yaw += Input.GetAxis("Mouse X") * 3f;
                        pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * 3f, 5f, 89f);
                    }
                    distance = Mathf.Clamp(distance - Input.mouseScrollDelta.y * 2f, 5f, 80f);
                }
                if (follow != null)
                {
                    pivot = Vector3.Lerp(pivot, follow.position, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));
                    if (Input.GetAxisRaw("Horizontal") != 0f || Input.GetAxisRaw("Vertical") != 0f) follow = null;
                }
                var yawRot = Quaternion.Euler(0f, yaw + 180f, 0f);
                pivot += (yawRot * Vector3.right * Input.GetAxisRaw("Horizontal")
                          + yawRot * Vector3.forward * Input.GetAxisRaw("Vertical")) * (12f * Time.unscaledDeltaTime);
                rot = Quaternion.Euler(pitch, yaw + 180f, 0f);
                pos = pivot - rot * Vector3.forward * distance;
            }
            else
            {
                if (!TryFixedPose(Preset, out pos, out rot))
                {
                    var pose = Preset == CameraPreset.TopDown ? topDownPose : overviewPose;
                    pos = pose.position; rot = pose.rotation;
                }
            }

            float k = 1f - Mathf.Exp(-transitionSpeed * Time.unscaledDeltaTime);
            smoothPos = Vector3.Lerp(smoothPos, pos, k);
            smoothRot = Quaternion.Slerp(smoothRot, rot, k);
            Vector3 offset = Vector3.zero;
            if (shake > 0f)
            {
                shake -= Time.unscaledDeltaTime;
                offset = Random.insideUnitSphere * 0.15f * Mathf.Clamp01(shake);
            }
            cam.transform.SetPositionAndRotation(smoothPos + offset, smoothRot);
        }
    }
}
