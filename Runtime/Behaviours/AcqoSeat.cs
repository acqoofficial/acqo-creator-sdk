using UnityEngine;

// Data-only creator component: no Unity message methods, so nothing runs
// when a bundle loads. The game reads these fields and acts on them.
namespace Acqo.Creator
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ACQO/Seat")]
    public sealed class AcqoSeat : MonoBehaviour
    {
        [Tooltip("Where the avatar's hips go. Defaults to this object.")]
        public Transform sitPoint;
        public Vector3 exitOffset = new(0, 0, 0.6f);

        private void OnDrawGizmosSelected()
        {
            Transform point = sitPoint ? sitPoint : transform;
            Gizmos.color = new Color(0.95f, 0.75f, 0.3f);
            Gizmos.DrawWireCube(point.position, new Vector3(0.45f, 0.1f, 0.45f));
            Gizmos.DrawLine(point.position, point.position + point.rotation * exitOffset);
        }
    }
}
