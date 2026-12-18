using UnityEngine;

namespace Acqo.Creator
{
    // Values are sent to the server as lowercase names; keep this list in step
    // with the category check on acqo_private.creator_content. New item types use AcqoItemKind.
    public enum AcqoItemCategory
    {
        Cloth, Top, Bottom, Hat, Accessory
    }

    // Serialized as an int: append new values only, never reorder.
    public enum AcqoItemKind
    {
        RigidWearable = 0,
        SkinnedClothing = 1,
        Decor = 2,
        HeldItem = 3,
        Emote = 4
    }

    [DisallowMultipleComponent]
    [AddComponentMenu("ACQO/Item")]
    public sealed class AcqoItem : MonoBehaviour
    {
        public string displayName;
        public AcqoItemKind kind;
        [Tooltip("Wearable slot. Used by Rigid Wearable and Skinned Clothing.")]
        public AcqoItemCategory category;
        [TextArea] public string description;
        public string[] tags = System.Array.Empty<string>();
        [Tooltip("Humanoid animation played by an Emote item.")]
        public AnimationClip emote;

        // Rigid wearables: where the item sits on the standard ACQO avatar. Set by "Try on avatar" in the
        // Creator SDK. Avatar space: origin between the soles, metres on the 1.2 m avatar, avatar axes.
        // The game attaches the item to the slot's bone from this pose and then follows every body shape.
        [HideInInspector] public bool fitted;
        [HideInInspector] public Vector3 fitPosition;
        [HideInInspector] public Vector3 fitRotation;
        [HideInInspector] public float fitScale = 1f;

        public AcqoContentKind ContentKind => AcqoAllowList.ToContentKind(kind);
    }
}
