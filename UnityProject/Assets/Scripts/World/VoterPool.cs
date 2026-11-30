using System.Collections.Generic;
using Electoral.Core;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>Spawns a voter on arrival and recycles it when it has left the station.</summary>
    public sealed class VoterPool : MonoBehaviour
    {
        public VoterView prefab;

        readonly Dictionary<int, VoterView> active = new Dictionary<int, VoterView>();
        readonly HashSet<VoterView> leaving = new HashSet<VoterView>();
        readonly Stack<VoterView> free = new Stack<VoterView>();

        public int ActiveCount => active.Count;
        public int LeavingCount => leaving.Count;
        public bool TryGet(int id, out VoterView view) => active.TryGetValue(id, out view);
        public IEnumerable<KeyValuePair<int, VoterView>> Active => active;

        public VoterView Spawn(VoterRecord rec, Vector3 position)
        {
            if (active.TryGetValue(rec.Id, out var existing)) { Destroy(existing); } // should not happen
            var view = free.Count > 0 ? free.Pop() : Instantiate(prefab, transform);
            view.gameObject.SetActive(true);
            view.Pool = this;
            view.name = "Voter " + rec.Id;
            view.Init(rec.Id, rec, position, rec.State);
            active[rec.Id] = view;
            return view;
        }

        /// <summary>The voter is no longer tracked by id (their id may come back later), but is still on screen.</summary>
        public VoterView Detach(int id)
        {
            if (!active.TryGetValue(id, out var v)) return null;
            active.Remove(id);
            leaving.Add(v);
            return v;
        }

        /// <summary>A voter that was detached to wait outside is tracked by id again (it comes back to retry).</summary>
        public void Reattach(int id, VoterView v)
        {
            leaving.Remove(v);
            v.Reenter();
            active[id] = v;
        }

        public void Release(VoterView v)
        {
            leaving.Remove(v);
            if (active.TryGetValue(v.VoterId, out var a) && a == v) active.Remove(v.VoterId);
            v.gameObject.SetActive(false);
            free.Push(v);
        }

        public void ReleaseAll()
        {
            foreach (var v in new List<VoterView>(active.Values)) Release(v);
            foreach (var v in new List<VoterView>(leaving)) Release(v);
        }
    }
}
