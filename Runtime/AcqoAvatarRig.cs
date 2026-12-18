using System.Collections.Generic;

namespace Acqo.Creator
{
    /// <summary>
    /// The ACQO avatar skeleton. Skinned clothing is bound to these bones by name: the game swaps the
    /// item's own bones for the avatar's, so a bone with any other name cannot be worn.
    /// </summary>
    public static class AcqoAvatarRig
    {
        public static readonly IReadOnlyCollection<string> Bones = new HashSet<string>
        {
            "Armature", "Hips", "Spine", "Chest", "UpperChest", "Neck", "Head", "Head_end",
            "Shoulder.L", "UpperArm.L", "LowerArm.L", "Hand.L",
            "IndexProximal.L", "IndexIntermediate.L", "IndexDistal.L", "IndexTip.L", "IndexTip.L_end",
            "Shoulder.R", "UpperArm.R", "LowerArm.R", "Hand.R",
            "IndexProximal.R", "IndexIntermediate.R", "IndexDistal.R", "IndexTip.R", "IndexTip.R_end",
            "UpperLeg.L", "LowerLeg.L", "Foot.L", "Toes.L", "ToeTip.L", "ToeTip.L_end",
            "UpperLeg.R", "LowerLeg.R", "Foot.R", "Toes.R", "ToeTip.R", "ToeTip.R_end"
        };

        public static bool HasBone(string name) => name != null && ((HashSet<string>)Bones).Contains(name);
    }
}
