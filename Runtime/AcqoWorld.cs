using UnityEngine;

namespace Acqo.Creator
{
    [DisallowMultipleComponent]
    [AddComponentMenu("ACQO/World")]
    public sealed class AcqoWorld : MonoBehaviour
    {
        public string displayName;
        public string[] tags = System.Array.Empty<string>();
        [TextArea] public string description;
    }
}
