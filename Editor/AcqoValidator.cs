using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Acqo.Creator.Editor
{
    public sealed class AcqoValidationIssue
    {
        public string Code { get; }
        public string Message { get; }
        public Object Context { get; }

        internal AcqoValidationIssue(string code, string message, Object context)
        {
            Code = code;
            Message = message;
            Context = context;
        }
    }

    public sealed class AcqoValidationReport
    {
        private readonly List<AcqoValidationIssue> issues = new();
        public IReadOnlyList<AcqoValidationIssue> Issues => issues;
        private readonly List<AcqoValidationIssue> warnings = new();
        public IReadOnlyList<AcqoValidationIssue> Warnings => warnings;
        public bool Passed => issues.Count == 0;
        public AcqoContentKind Kind { get; internal set; }
        public long Triangles { get; internal set; }
        public long TextureSourceBytes { get; internal set; }
        public int RigBones { get; internal set; }
        public int Materials { get; internal set; }
        public int SkinnedRenderers { get; internal set; }
        public int Lights { get; internal set; }
        public int AudioZones { get; internal set; }
        public int LuaScripts { get; internal set; }
        public HashSet<string> ComponentTypes { get; } = new(StringComparer.Ordinal);
        public AcqoPerformanceRank Rank => AcqoPerformance.Rate(this);

        internal void Error(string code, string message, Object context)
        {
            issues.Add(new AcqoValidationIssue(code, message, context));
        }

        internal void Warn(string code, string message, Object context)
        {
            warnings.Add(new AcqoValidationIssue(code, message, context));
        }

        public AcqoContentStats ToStats() => new()
        {
            triangles = Triangles, textureSourceBytes = TextureSourceBytes, materials = Materials,
            skinnedRenderers = SkinnedRenderers, rigBones = RigBones, lights = Lights,
            audioZones = AudioZones, luaScripts = LuaScripts, performanceRank = Rank.ToString()
        };
    }

    public static class AcqoValidator
    {
        public const int ItemTriangleLimit = 20_000;
        public const int WorldTriangleLimit = 1_000_000;
        public const long ItemTextureSourceLimit = 100_000_000;
        public const long WorldTextureSourceLimit = 200_000_000;
        public const int ItemRigBoneLimit = 1_000;

        public const int MaxTags = 5;

        public static AcqoValidationReport Validate(AcqoItem item, AcqoValidationPolicy policy)
        {
            var report = new AcqoValidationReport { Kind = item ? item.ContentKind : AcqoContentKind.RigidWearable };
            if (!item)
            {
                report.Error("ITEM_REQUIRED", "Select an object with an ACQO Item component.", null);
                return report;
            }

            if (PrefabUtility.IsPartOfPrefabAsset(item) && PrefabUtility.GetPrefabAssetType(item) == PrefabAssetType.Model)
            {
                report.Error("ITEM_PREFAB", "Wrap the imported model in an editable prefab.", item);
            }

            CheckRoot(item, item.displayName, report);
            CheckTags(item.tags, item, report);
            AcqoContentKind kind = item.ContentKind;
            if (!Enum.IsDefined(typeof(AcqoItemKind), item.kind))
            {
                report.Error("ITEM_KIND", "Choose a supported item type.", item);
            }

            bool wearable = kind == AcqoContentKind.RigidWearable || kind == AcqoContentKind.SkinnedClothing;
            if (wearable && !Enum.IsDefined(typeof(AcqoItemCategory), item.category))
            {
                report.Error("ITEM_CATEGORY", "Choose a supported item category.", item);
            }

            CheckContents(item, policy, kind, report);
            if (kind == AcqoContentKind.Emote)
            {
                if (!item.emote)
                    report.Error("EMOTE_CLIP_REQUIRED", "Assign a humanoid animation clip to the Emote item.", item);
                else if (!item.emote.isHumanMotion)
                    report.Error("EMOTE_NOT_HUMANOID", "Import the emote animation as a Humanoid clip.", item.emote);
                else if (item.emote.length > 30f)
                    report.Error("EMOTE_TOO_LONG", "Keep emotes at 30 seconds or less.", item.emote);
            }
            else if (report.Triangles == 0)
            {
                report.Error("ITEM_MESH_REQUIRED", "Add a renderable triangle mesh to the item.", item);
            }

            if (kind == AcqoContentKind.SkinnedClothing && report.SkinnedRenderers == 0)
            {
                report.Error("CLOTHING_SKIN_REQUIRED", "Skinned clothing needs a Skinned Mesh Renderer bound to the ACQO rig.", item);
            }

            CheckBudget(report.Triangles, ItemTriangleLimit, "TRIANGLE_LIMIT", "triangles", item, report);
            CheckBudget(report.TextureSourceBytes, ItemTextureSourceLimit, "ITEM_TEXTURE_SOURCE_LIMIT", "texture source bytes", item, report);
            CheckBudget(report.RigBones, ItemRigBoneLimit, "ITEM_RIG_BONE_LIMIT", "rig bones", item, report);
            return report;
        }

        public static AcqoValidationReport Validate(AcqoWorld world, AcqoValidationPolicy policy)
        {
            var report = new AcqoValidationReport { Kind = AcqoContentKind.World };
            if (!world)
            {
                report.Error("WORLD_REQUIRED", "Select a scene root with an ACQO World component.", null);
                return report;
            }

            CheckRoot(world, world.displayName, report);
            CheckTags(world.tags, world, report);
            if (!world.gameObject.scene.IsValid() || !world.gameObject.scene.isLoaded ||
                EditorUtility.IsPersistent(world) ||
                UnityEditor.SceneManagement.PrefabStageUtility.GetPrefabStage(world.gameObject) != null)
            {
                report.Error("WORLD_SCENE", "Place the world in a loaded Unity scene.", world);
            }
            else
            {
                foreach (GameObject root in world.gameObject.scene.GetRootGameObjects())
                {
                    if (root != world.gameObject)
                    {
                        report.Error("WORLD_EXTRA_ROOT", "Move scene objects under the ACQO World root.", root);
                    }
                }
            }

            AcqoSpawnPoint[] spawns = world.GetComponentsInChildren<AcqoSpawnPoint>(true);
            Collider[] colliders = world.GetComponentsInChildren<Collider>();
            int usableSpawns = 0;
            foreach (AcqoSpawnPoint spawn in spawns)
            {
                if (spawn.transform == world.transform || !spawn.gameObject.activeInHierarchy || !spawn.enabled)
                {
                    report.Error("SPAWN_INACTIVE", "Use a separate, active child object for the spawn point.", spawn);
                    continue;
                }

                if (!IsFinite(spawn.EffectiveRadius) || spawn.EffectiveRadius < 0 ||
                    !IsFinite(spawn.transform.position.x) || !IsFinite(spawn.transform.position.y) ||
                    !IsFinite(spawn.transform.position.z))
                {
                    report.Error("SPAWN_RANGE", "Use a finite spawn position and a nonnegative radius.", spawn);
                    continue;
                }

                if (!HasFloorNearSpawn(spawn, colliders))
                {
                    report.Error("SPAWN_FLOOR", "Place the spawn point or its radius over a non-trigger walkable collider.", spawn);
                    continue;
                }

                usableSpawns++;
            }

            if (usableSpawns == 0)
            {
                report.Error("SPAWN_REQUIRED", "Add an active ACQO Spawn Point below the World root.", world);
            }

            CheckContents(world, policy, AcqoContentKind.World, report);
            CheckBudget(report.Triangles, WorldTriangleLimit, "TRIANGLE_LIMIT", "triangles", world, report);
            CheckBudget(report.TextureSourceBytes, WorldTextureSourceLimit, "WORLD_TEXTURE_SOURCE_LIMIT", "texture source bytes", world, report);
            return report;
        }

        private static bool HasFloorNearSpawn(AcqoSpawnPoint spawn, Collider[] colliders)
        {
            Vector3 origin = spawn.transform.position + Vector3.up * 0.25f;
            if (HasFloor(origin, colliders))
                return true;

            float radius = spawn.EffectiveRadius;
            if (radius == 0f)
                return false;

            // Check candidate points around the spawn circle without running the scene.
            for (int index = 0; index < 8; index++)
            {
                float angle = index * (Mathf.PI / 4f);
                Vector3 point = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                if (HasFloor(point, colliders))
                    return true;
            }

            return false;
        }

        private static bool HasFloor(Vector3 origin, Collider[] colliders)
        {
            if (!IsFinite(origin.x) || !IsFinite(origin.y) || !IsFinite(origin.z))
                return false;

            const float minimumUpwardNormal = 0.65f;
            var ray = new Ray(origin, Vector3.down);
            foreach (Collider collider in colliders)
            {
                if (collider.enabled && !collider.isTrigger && collider.Raycast(ray, out var hit, 1.25f) &&
                    hit.normal.y >= minimumUpwardNormal)
                    return true;
            }

            return false;
        }

        private static void CheckRoot(Component descriptor, string displayName, AcqoValidationReport report)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                report.Error("NAME_REQUIRED", "Enter a display name.", descriptor);
            }

            // Where the root sits in the creator's scene does not matter: the game places content itself.
        }

        // Magica Cloth on clothing: a few simulations at most, built by the game at wear time.
        private static void CheckCloth(Component descriptor, AcqoValidationReport report)
        {
            int cloths = 0, colliders = 0;
            foreach (MonoBehaviour behaviour in descriptor.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (!behaviour || !AcqoAllowList.IsCloth(behaviour.GetType()))
                    continue;
                if (!AcqoAllowList.IsClothSimulation(behaviour.GetType()))
                {
                    colliders++;
                    continue;
                }
                cloths++;
                var data = new SerializedObject(behaviour);
                SerializedProperty preBuild = data.FindProperty("serializeData2.preBuildData.enabled");
                if (preBuild != null && preBuild.boolValue)
                    report.Error("CLOTH_PREBUILD", $"Turn off Pre-Build on the Magica Cloth of \"{behaviour.gameObject.name}\". The game builds the cloth when the item is worn.", behaviour);
                SerializedProperty type = data.FindProperty("serializeData.clothType");
                if (type != null && type.enumValueIndex != 0)
                    report.Error("CLOTH_TYPE", $"Set the Magica Cloth of \"{behaviour.gameObject.name}\" to Mesh Cloth. Bone Cloth needs extra bones, which clothing cannot add to the ACQO avatar.", behaviour);
            }
            if (cloths > AcqoAllowList.MaxClothPerItem)
                report.Error("CLOTH_COUNT", $"Use at most {AcqoAllowList.MaxClothPerItem} Magica Cloth components on one item (found {cloths}).", descriptor);
            if (colliders > AcqoAllowList.MaxClothCollidersPerItem)
                report.Error("CLOTH_COLLIDER_COUNT", $"Use at most {AcqoAllowList.MaxClothCollidersPerItem} Magica colliders on one item (found {colliders}).", descriptor);
        }

        private static void CheckTags(string[] tags, Object context, AcqoValidationReport report)
        {
            tags ??= Array.Empty<string>();
            if (tags.Length > MaxTags)
            {
                report.Error("WORLD_TAG_COUNT", "Use at most five tags.", context);
            }

            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string tag in tags)
            {
                if (string.IsNullOrWhiteSpace(tag) || !unique.Add(tag.Trim().Normalize(NormalizationForm.FormC)))
                {
                    report.Error("WORLD_TAG_INVALID", "Remove blank or duplicate tags.", context);
                    break;
                }
            }
        }

        /// <summary>The game wears clothing by swapping its bones for the avatar's (by name) and gives it the
        /// avatar's body shapes, which needs the mesh data at run time.</summary>
        private static void CheckClothingRig(SkinnedMeshRenderer renderer, AcqoValidationReport report)
        {
            foreach (Transform bone in renderer.bones)
            {
                if (bone && !AcqoAvatarRig.HasBone(bone.name))
                {
                    report.Error("CLOTHING_BONE_UNKNOWN",
                        $"\"{renderer.name}\" is bound to the bone \"{bone.name}\", which is not in the ACQO skeleton. " +
                        "Bind the clothing to the ACQO armature only (Hips, Spine, Chest, UpperChest, Neck, Head, arms, legs).", bone);
                    break;
                }
            }
            if (renderer.rootBone && !AcqoAvatarRig.HasBone(renderer.rootBone.name))
                report.Error("CLOTHING_BONE_UNKNOWN",
                    $"The root bone of \"{renderer.name}\" (\"{renderer.rootBone.name}\") is not in the ACQO skeleton. Set it to Hips.", renderer);
            if (renderer.sharedMesh && !renderer.sharedMesh.isReadable)
                report.Error("MESH_NOT_READABLE",
                    $"Turn on Read/Write for \"{renderer.sharedMesh.name}\" so the clothing can follow slim and full bodies.", renderer.sharedMesh);
        }

        private static string KindLabel(AcqoContentKind kind) => kind switch
        {
            AcqoContentKind.World => "worlds",
            AcqoContentKind.RigidWearable => "wearables (they follow the avatar, so no colliders or physics)",
            AcqoContentKind.SkinnedClothing => "clothing (it follows the avatar, so no colliders or physics)",
            AcqoContentKind.Decor => "decor",
            AcqoContentKind.HeldItem => "held items",
            _ => "emotes"
        };

        private static void CheckContents(Component descriptor, AcqoValidationPolicy policy,
            AcqoContentKind kind, AcqoValidationReport report)
        {
            bool world = kind == AcqoContentKind.World;
            foreach (Component component in descriptor.GetComponentsInChildren<Component>(true))
            {
                if (!component)
                {
                    report.Error("COMPONENT_MISSING", "Remove or replace the missing script.", descriptor);
                    continue;
                }

                Type type = component.GetType();
                report.ComponentTypes.Add(type.FullName);
                if (component != descriptor && !AcqoAllowList.IsAllowed(type, kind))
                {
                    report.Error("COMPONENT_NOT_ALLOWED",
                        $"{ObjectNames.NicifyVariableName(type.Name)} on \"{component.gameObject.name}\" is not allowed on {KindLabel(kind)}. Remove it.",
                        component);
                }
            }

            CheckBehaviours(descriptor, kind, report);
            if (kind == AcqoContentKind.SkinnedClothing)
                CheckCloth(descriptor, report);

            var materials = new HashSet<Material>();
            foreach (MeshRenderer renderer in descriptor.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                CheckRenderer(renderer, filter ? filter.sharedMesh : null, report, materials);
            }

            var bones = new HashSet<Transform>();
            foreach (SkinnedMeshRenderer renderer in descriptor.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                report.SkinnedRenderers++;
                CheckRenderer(renderer, renderer.sharedMesh, report, materials);
                if (!world)
                {
                    foreach (Transform bone in renderer.bones)
                        if (bone)
                            bones.Add(bone);
                }
                if (kind == AcqoContentKind.SkinnedClothing)
                    CheckClothingRig(renderer, report);
            }
            report.RigBones = bones.Count;
            report.Materials = materials.Count;

            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (Material material in materials)
            {
                CheckShader(material, policy, report);
                if (!material.shader)
                {
                    continue;
                }

                foreach (string property in material.GetTexturePropertyNames())
                {
                    Texture texture = material.GetTexture(property);
                    if (texture)
                    {
                        AddTextureSource(texture, paths, report);
                    }
                }
            }
        }

        private static void CheckBehaviours(Component descriptor, AcqoContentKind kind, AcqoValidationReport report)
        {
            Transform root = descriptor.transform;
            report.Lights = descriptor.GetComponentsInChildren<Light>(true).Length;
            if (report.Lights > AcqoContentSanitizer.MaxWorldLights)
            {
                report.Error("LIGHT_LIMIT", $"Use at most {AcqoContentSanitizer.MaxWorldLights} lights; bake the rest.", descriptor);
            }

            foreach (AcqoAudioZone zone in descriptor.GetComponentsInChildren<AcqoAudioZone>(true))
            {
                report.AudioZones++;
                if (!zone.clip)
                    report.Error("AUDIO_CLIP_REQUIRED", "Assign an audio clip to the Audio Zone.", zone);
                else if (zone.clip.length > 600f)
                    report.Error("AUDIO_CLIP_TOO_LONG", "Keep audio clips at 10 minutes or less.", zone.clip);
            }

            foreach (AcqoTeleport teleport in descriptor.GetComponentsInChildren<AcqoTeleport>(true))
            {
                if (!teleport.destination || !teleport.destination.IsChildOf(root))
                    report.Error("TELEPORT_DESTINATION", "Point the teleport at an object inside this content.", teleport);
            }

            foreach (AcqoSeat seat in descriptor.GetComponentsInChildren<AcqoSeat>(true))
            {
                if (seat.sitPoint && !seat.sitPoint.IsChildOf(root))
                    report.Error("SEAT_POINT", "Keep the seat's sit point inside this content.", seat);
            }

            AcqoLuaScript[] scripts = descriptor.GetComponentsInChildren<AcqoLuaScript>(true);
            report.LuaScripts = scripts.Length;
            if (scripts.Length > 0 && !AcqoLuaPolicy.RuntimeAvailable)
            {
                report.Error("LUA_NOT_YET", "Lua scripts are not supported in ACQO yet. Remove the ACQO Lua Script " +
                    "components and use ACQO Interactable, Seat, Teleport and Audio Zone for behaviour.", scripts[0]);
                return;
            }
            if (scripts.Length > AcqoLuaPolicy.MaxScriptsPerContent)
            {
                report.Error("LUA_SCRIPT_COUNT", $"Use at most {AcqoLuaPolicy.MaxScriptsPerContent} Lua scripts.", descriptor);
            }

            foreach (AcqoLuaScript script in scripts)
            {
                foreach (AcqoLuaIssue issue in AcqoLuaPolicy.Check(script.source))
                    report.Error(issue.Code, $"{script.name}: {issue}", script);
            }
        }

        private static void CheckRenderer(Renderer renderer, Mesh mesh, AcqoValidationReport report,
            HashSet<Material> materials)
        {
            if (!mesh)
            {
                report.Error("MESH_MISSING", "Assign a mesh to the renderer.", renderer);
                return;
            }

            Material[] slots = renderer.sharedMaterials;
            if (slots.Length != mesh.subMeshCount)
            {
                report.Error("MATERIAL_SLOT_COUNT", "Assign exactly one material per mesh submesh.", renderer);
            }

            foreach (Material material in slots)
            {
                if (material)
                {
                    materials.Add(material);
                }
                else
                {
                    report.Error("MATERIAL_MISSING", "Assign a material to each renderer slot.", renderer);
                }
            }

            for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
            {
                if (mesh.GetTopology(subMesh) != MeshTopology.Triangles)
                {
                    report.Error("MESH_TOPOLOGY", "Use triangle topology for each render submesh.", renderer);
                    continue;
                }

                report.Triangles += mesh.GetIndexCount(subMesh) / 3L;
            }
        }

        private static void CheckShader(Material material, AcqoValidationPolicy policy,
            AcqoValidationReport report)
        {
            Shader shader = material.shader;
            AcqoShaderRule rule = policy && shader && policy.shaders != null
                ? Array.Find(policy.shaders, candidate => candidate != null && candidate.shader == shader)
                : null;
            if (rule == null)
            {
                report.Error("SHADER_NOT_IN_POLICY", "Assign a shader listed in the local ACQO validation policy.", material);
                return;
            }

            if (!string.IsNullOrWhiteSpace(rule.emissionStrengthProperty))
            {
                int index = shader.FindPropertyIndex(rule.emissionStrengthProperty);
                if (index < 0 || (shader.GetPropertyType(index) != ShaderPropertyType.Float &&
                                  shader.GetPropertyType(index) != ShaderPropertyType.Range))
                {
                    report.Error("EMISSION_RULE", "The policy emission strength must be a Float or Range shader property.", material);
                }
                else if (!InUnitInterval(material.GetFloat(rule.emissionStrengthProperty)))
                {
                    report.Error("EMISSION_RANGE", "Set emission strength between 0 and 1.", material);
                }
            }

            CheckEmissionColor(material, shader, rule.emissionColorProperty, report);
            if (rule.additionalEmissionColorProperties != null)
            {
                foreach (string property in rule.additionalEmissionColorProperties)
                    CheckEmissionColor(material, shader, property, report);
            }
        }

        private static void CheckEmissionColor(Material material, Shader shader, string property,
            AcqoValidationReport report)
        {
            if (string.IsNullOrWhiteSpace(property))
                return;

            int index = shader.FindPropertyIndex(property);
            if (index < 0 || shader.GetPropertyType(index) != ShaderPropertyType.Color)
            {
                report.Error("EMISSION_RULE", $"The emission policy property {property} must be a shader color.", material);
                return;
            }

            Color color = material.GetColor(property);
            if (!InUnitInterval(color.r) || !InUnitInterval(color.g) || !InUnitInterval(color.b))
                report.Error("EMISSION_RANGE", $"Set each {property} RGB channel between 0 and 1.", material);
        }

        private static void AddTextureSource(Texture texture, HashSet<string> paths, AcqoValidationReport report)
        {
            string path = AssetDatabase.GetAssetPath(texture);
            if (string.IsNullOrEmpty(path) || !(texture is Texture2D) || AssetImporter.GetAtPath(path) is not TextureImporter)
            {
                report.Error("TEXTURE_SOURCE", "Use a measurable, separately imported 2D texture file.", texture);
                return;
            }

            if (!paths.Add(path))
            {
                return;
            }

            string source = Path.GetFullPath(path);
            if (path.StartsWith("Packages/", StringComparison.Ordinal))
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
                if (package != null)
                {
                    source = Path.Combine(package.resolvedPath, path[(package.assetPath.Length + 1)..]);
                }
            }

            try
            {
                report.TextureSourceBytes += new FileInfo(source).Length;
            }
            catch (IOException)
            {
                report.Error("TEXTURE_SIZE_UNAVAILABLE", "Unity could not read the texture source size.", texture);
            }
            catch (UnauthorizedAccessException)
            {
                report.Error("TEXTURE_SIZE_UNAVAILABLE", "Unity could not read the texture source size.", texture);
            }
        }

        private static void CheckBudget(long value, long limit, string code, string unit,
            Object context, AcqoValidationReport report)
        {
            if (value > limit)
            {
                string actual = value.ToString("N0", CultureInfo.InvariantCulture);
                string maximum = limit.ToString("N0", CultureInfo.InvariantCulture);
                report.Error(code, $"{actual} {unit} exceeds the limit of {maximum}.", context);
            }
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool InUnitInterval(float value) => value >= 0 && value <= 1;
    }
}
