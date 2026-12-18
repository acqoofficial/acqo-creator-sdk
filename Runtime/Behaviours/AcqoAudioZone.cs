using UnityEngine;

// Data-only creator component: no Unity message methods, so nothing runs
// when a bundle loads. The game reads these fields and acts on them.
namespace Acqo.Creator
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ACQO/Audio Zone")]
    public sealed class AcqoAudioZone : MonoBehaviour
    {
        public const float MaxRadius = 30f;

        public AudioClip clip;
        [Range(0f, 1f)] public float volume = 0.6f;
        public bool loop = true;
        public bool playOnEnter = true;
        [Range(0.5f, MaxRadius)] public float radius = 6f;

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 0.7f, 1f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
