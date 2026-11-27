using UnityEngine;

namespace Electoral.World
{
    public enum ZoneKind { Entrance, Exit }

    /// <summary>Marks the spawn point and the exit of the station in the scene.</summary>
    public sealed class ZoneAnchor : MonoBehaviour
    {
        public ZoneKind kind;
        void OnDrawGizmos()
        {
            Gizmos.color = kind == ZoneKind.Entrance ? Color.green : Color.red;
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.5f, new Vector3(1.2f, 1f, 1.2f));
        }
    }
}
