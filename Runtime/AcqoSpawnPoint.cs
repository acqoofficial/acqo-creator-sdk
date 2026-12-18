using UnityEngine;

namespace Acqo.Creator
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ACQO/Spawn Point")]
    public sealed class AcqoSpawnPoint : MonoBehaviour
    {
        public bool useRadius;
        [Min(0)] public float radius = 2;
        public float EffectiveRadius => useRadius ? radius : 0;

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.12f, 0.78f, 0.64f);
            Vector3 center = transform.position;
            Vector3 previous = center + Vector3.right * EffectiveRadius;
            for (int step = 1; step <= 32; step++)
            {
                float angle = step * 2 * Mathf.PI / 32;
                Vector3 next = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * EffectiveRadius;
                Gizmos.DrawLine(previous, next);
                previous = next;
            }

            Gizmos.DrawLine(center, center + Vector3.up * 0.65f);
            Gizmos.DrawRay(center, transform.forward * 0.65f);
        }
    }
}
