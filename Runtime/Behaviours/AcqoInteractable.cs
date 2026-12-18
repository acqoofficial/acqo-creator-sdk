using UnityEngine;

// Data-only creator component: no Unity message methods, so nothing runs
// when a bundle loads. The game reads these fields and acts on them.
namespace Acqo.Creator
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ACQO/Interactable")]
    public sealed class AcqoInteractable : MonoBehaviour
    {
        public const float MaxDistanceLimit = 5f;

        [Tooltip("Shown to the player, for example \"Open\" or \"Sit\".")]
        public string prompt = "Use";
        [Range(0.5f, MaxDistanceLimit)] public float maxDistance = 2f;
        [Tooltip("Event name delivered to this object's Lua script (acqo.onInteract).")]
        public string eventName = "interact";
    }
}
