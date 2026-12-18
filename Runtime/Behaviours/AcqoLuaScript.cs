using UnityEngine;

// Data-only creator component: no Unity message methods, so nothing runs
// when a bundle loads. The game reads these fields and acts on them.
namespace Acqo.Creator
{
    [DisallowMultipleComponent]
    [AddComponentMenu("")] // hidden until the game runs Lua (AcqoLuaPolicy.RuntimeAvailable)
    public sealed class AcqoLuaScript : MonoBehaviour
    {
        [TextArea(8, 40)] public string source = "-- acqo.onInteract(function(player) end)\n";
    }
}
