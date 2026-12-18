using UnityEngine;

// Data-only creator component: no Unity message methods, so nothing runs
// when a bundle loads. The game reads these fields and acts on them.
namespace Acqo.Creator
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ACQO/Teleport")]
    public sealed class AcqoTeleport : MonoBehaviour
    {
        [Tooltip("Destination inside the same world.")]
        public Transform destination;
        [Range(0.3f, 5f)] public float triggerRadius = 1f;

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.7f, 0.45f, 1f);
            Gizmos.DrawWireSphere(transform.position, triggerRadius);
            if (destination)
                Gizmos.DrawLine(transform.position, destination.position);
        }
    }
}
