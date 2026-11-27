using UnityEngine;

namespace Electoral.World
{
    /// <summary>
    /// A queue lane. The transform is the head slot (slot 0); <c>forward</c> points toward the back of
    /// the line. Slots wrap into extra rows (to the right) so a long queue stays on the floor.
    /// Layout lives in the scene: move/rotate this object, nothing in code.
    /// </summary>
    public sealed class Lane : MonoBehaviour
    {
        [Tooltip("0 verification, 1 booth, 2 urn")] public int stage;
        [Min(0.2f)] public float spacing = 0.8f;
        [Min(1)] public int slotsPerRow = 12;
        [Min(0.2f)] public float rowSpacing = 1.0f;

        public Vector3 Slot(int index)
        {
            int row = index / slotsPerRow, col = index % slotsPerRow;
            return transform.position + transform.forward * (col * spacing) + transform.right * (row * rowSpacing);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.8f);
            for (int i = 0; i < slotsPerRow * 3; i++) Gizmos.DrawWireSphere(Slot(i) + Vector3.up * 0.05f, 0.18f);
            Gizmos.color = Color.yellow;
            Gizmos.DrawSphere(Slot(0) + Vector3.up * 0.05f, 0.22f);
        }
    }
}
