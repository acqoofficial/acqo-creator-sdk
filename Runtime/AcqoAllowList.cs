using System;
using System.Collections.Generic;
using UnityEngine;

namespace Acqo.Creator
{
    public enum AcqoContentKind
    {
        World,
        RigidWearable,
        SkinnedClothing,
        Decor,
        HeldItem,
        Emote
    }

    // The single list of component types creator content may contain. The SDK
    // validator rejects anything else and the game strips anything else at load,
    // so a modified SDK cannot widen it. Creator C# never runs: every allowed
    // MonoBehaviour below is an inert data holder read by the game.
    public static class AcqoAllowList
    {
        private static readonly Type[] Render =
        {
            typeof(Transform), typeof(MeshFilter), typeof(MeshRenderer),
            typeof(SkinnedMeshRenderer), typeof(LODGroup)
        };

        private static readonly Type[] Physics =
        {
            typeof(BoxCollider), typeof(SphereCollider), typeof(CapsuleCollider), typeof(MeshCollider)
        };

        private static readonly Dictionary<AcqoContentKind, HashSet<Type>> Allowed = new()
        {
            [AcqoContentKind.World] = Set(Render, Physics, new[]
            {
                typeof(AcqoWorld), typeof(AcqoSpawnPoint), typeof(Light), typeof(Animator),
                typeof(AcqoInteractable), typeof(AcqoSeat), typeof(AcqoAudioZone),
                typeof(AcqoTeleport), typeof(AcqoLuaScript)
            }),
            [AcqoContentKind.RigidWearable] = Set(Render, new[] { typeof(AcqoItem) }),
            [AcqoContentKind.SkinnedClothing] = Set(Render, new[] { typeof(AcqoItem) }),
            [AcqoContentKind.Decor] = Set(Render, Physics, new[]
            {
                typeof(AcqoItem), typeof(Animator), typeof(AcqoInteractable), typeof(AcqoSeat),
                typeof(AcqoAudioZone), typeof(AcqoLuaScript)
            }),
            [AcqoContentKind.HeldItem] = Set(Render, new[]
            {
                typeof(AcqoItem), typeof(Animator), typeof(AcqoInteractable), typeof(AcqoAudioZone),
                typeof(AcqoLuaScript)
            }),
            [AcqoContentKind.Emote] = Set(new[] { typeof(Transform), typeof(AcqoItem) }),
        };

        public static bool IsAllowed(Type type, AcqoContentKind kind)
        {
            if (type == null)
                return false;
            if (kind == AcqoContentKind.World && IsUrpLightData(type))
                return true;
            if (kind == AcqoContentKind.SkinnedClothing && IsCloth(type))
                return true;
            return Allowed.TryGetValue(kind, out HashSet<Type> set) && set.Contains(type);
        }

        public static IReadOnlyCollection<Type> TypesFor(AcqoContentKind kind) => Allowed[kind];

        public static bool AllowsLua(AcqoContentKind kind) => IsAllowed(typeof(AcqoLuaScript), kind);

        public static bool IsItem(AcqoContentKind kind) => kind != AcqoContentKind.World;

        public static AcqoContentKind ToContentKind(AcqoItemKind kind) => kind switch
        {
            AcqoItemKind.SkinnedClothing => AcqoContentKind.SkinnedClothing,
            AcqoItemKind.Decor => AcqoContentKind.Decor,
            AcqoItemKind.HeldItem => AcqoContentKind.HeldItem,
            AcqoItemKind.Emote => AcqoContentKind.Emote,
            _ => AcqoContentKind.RigidWearable
        };

        // Stable names used in manifests and on the server.
        public static string Key(AcqoContentKind kind) => kind switch
        {
            AcqoContentKind.World => "world",
            AcqoContentKind.RigidWearable => "rigid_wearable",
            AcqoContentKind.SkinnedClothing => "skinned_clothing",
            AcqoContentKind.Decor => "decor",
            AcqoContentKind.HeldItem => "held_item",
            AcqoContentKind.Emote => "emote",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static bool TryParseKey(string key, out AcqoContentKind kind)
        {
            foreach (AcqoContentKind candidate in Enum.GetValues(typeof(AcqoContentKind)))
            {
                if (Key(candidate) == key)
                {
                    kind = candidate;
                    return true;
                }
            }

            kind = default;
            return false;
        }

        /// <summary>
        /// Magica Cloth 2 on clothing: the cloth itself plus its own colliders. Its code is the copy compiled
        /// into the game (a bundle carries only the settings), matched by name so the package needs no
        /// reference to it. Where the game has no Magica Cloth, the component cannot load and is dropped.
        /// </summary>
        public static bool IsCloth(Type type) =>
            type != null && type.Assembly.GetName().Name == ClothAssembly && Array.IndexOf(ClothTypes, type.FullName) >= 0;

        /// <summary>The cloth simulation component itself (not its colliders).</summary>
        public static bool IsClothSimulation(Type type) => IsCloth(type) && type.FullName == ClothTypes[0];

        public const string ClothAssembly = "MagicaClothV2";
        public const int MaxClothPerItem = 2;
        public const int MaxClothCollidersPerItem = 16;
        private static readonly string[] ClothTypes =
        {
            "MagicaCloth2.MagicaCloth", "MagicaCloth2.MagicaCapsuleCollider", "MagicaCloth2.MagicaSphereCollider",
            "MagicaCloth2.MagicaPlaneCollider"
        };

        // URP adds this to every Light; matched by name so the package needs no URP reference.
        private static bool IsUrpLightData(Type type) =>
            type.FullName == "UnityEngine.Rendering.Universal.UniversalAdditionalLightData" &&
            type.Assembly.GetName().Name == "Unity.RenderPipelines.Universal.Runtime";

        private static HashSet<Type> Set(params Type[][] groups)
        {
            var set = new HashSet<Type>();
            foreach (Type[] group in groups)
                set.UnionWith(group);
            return set;
        }
    }
}
