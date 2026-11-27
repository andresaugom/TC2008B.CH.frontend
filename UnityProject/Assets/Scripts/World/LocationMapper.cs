using System.Collections.Generic;
using System.Linq;
using Electoral.Core;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>Converts the API's logical locations {zone, index} into world positions using scene anchors.</summary>
    public sealed class LocationMapper : MonoBehaviour
    {
        public Transform entrance;
        public Transform exit;

        readonly Lane[] lanes = new Lane[Stage.Count];
        readonly List<ResourceView>[] resources = { new List<ResourceView>(), new List<ResourceView>(), new List<ResourceView>() };

        public Vector3 Entrance => entrance != null ? entrance.position : Vector3.zero;
        public Vector3 Exit => exit != null ? exit.position : Vector3.zero;
        public IReadOnlyList<ResourceView> Resources(int stage) => resources[stage];

        void Awake() { Gather(); }

        public void Gather()
        {
            if (entrance == null || exit == null)
                foreach (var z in FindObjectsByType<ZoneAnchor>(FindObjectsSortMode.None))
                    if (z.kind == ZoneKind.Entrance) entrance = z.transform; else exit = z.transform;
            foreach (var l in FindObjectsByType<Lane>(FindObjectsSortMode.None)) lanes[l.stage] = l;
            for (int s = 0; s < Stage.Count; s++)
            {
                resources[s].Clear();
                resources[s].AddRange(FindObjectsByType<ResourceView>(FindObjectsSortMode.None)
                    .Where(r => r.stage == s).OrderBy(r => r.index));
            }
        }

        public Vector3 QueueSlot(int stage, int index) => lanes[stage] != null ? lanes[stage].Slot(index) : Entrance;

        public Vector3 ResourcePoint(int stage, int index)
        {
            var list = resources[stage];
            if (index >= 0 && index < list.Count) return list[index].VoterPosition;
            return QueueSlot(stage, 0);
        }

        /// <summary>Logical location (as in the snapshot) to a world position.</summary>
        public Vector3 Map(string zone, int index)
        {
            switch (zone)
            {
                case Zone.QueueVerification: return QueueSlot(Stage.Verification, index);
                case Zone.Verifier: return ResourcePoint(Stage.Verification, index);
                case Zone.QueueBooth: return QueueSlot(Stage.Booth, index);
                case Zone.Booth: return ResourcePoint(Stage.Booth, index);
                case Zone.QueueUrn: return QueueSlot(Stage.Urn, index);
                case Zone.Urn: return ResourcePoint(Stage.Urn, index);
                default: return Entrance;
            }
        }
    }
}
