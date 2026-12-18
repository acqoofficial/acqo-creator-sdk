using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Acqo.Creator.Editor
{
    // ACQO Creator SDK wizard: type → content → info → check → build → upload.
    public sealed class AcqoCreatorSdkWindow : EditorWindow
    {
        private enum Choice { RigidWearable, SkinnedClothing, Decor, HeldItem, Emote, World }

        private static readonly string[] Steps = { "1 Type", "2 Content", "3 Details", "4 Check", "5 Try on", "6 Build", "7 Upload" };
        private const int FitStep = 4;

        private static readonly (Choice choice, string title, string hint)[] Choices =
        {
            (Choice.RigidWearable, "Wearable", "Hats, glasses, accessories"),
            (Choice.SkinnedClothing, "Clothing (skinned)", "Moves with the avatar"),
            (Choice.Decor, "Decor", "Place in rooms / worlds"),
            (Choice.HeldItem, "Held item", "Umbrellas, wands, etc."),
            (Choice.Emote, "Emote", "Gestures / animations"),
            (Choice.World, "World", "Scene + interactions"),
        };

        private static readonly Dictionary<string, string> FriendlyMessages = new()
        {
            ["NAME_REQUIRED"] = "Enter a name.",
            ["COMPONENT_MISSING"] = "Remove the missing script.",
            ["SHADER_NOT_IN_POLICY"] = "This shader is not allowed by ACQO.",
            ["TRIANGLE_LIMIT"] = "Too many triangles.",
            ["ITEM_TEXTURE_SOURCE_LIMIT"] = "Total texture size is over the limit.",
            ["WORLD_TEXTURE_SOURCE_LIMIT"] = "Total texture size is over the limit.",
            ["ITEM_MESH_REQUIRED"] = "Add a visible mesh.",
            ["SPAWN_REQUIRED"] = "Add an ACQO Spawn Point under the world.",
            ["SPAWN_FLOOR"] = "The spawn point must be above a floor with a collider.",
            ["WORLD_EXTRA_ROOT"] = "Move everything in the scene under the ACQO World.",
            ["SCRIPT_NOT_ALLOWED"] = "C# scripts are not allowed. Use ACQO components instead.",
            ["BINARY_NOT_ALLOWED"] = "Code or binary files (DLL, etc.) cannot be uploaded.",
            ["LUA_FORBIDDEN"] = "The Lua script uses something outside the sandbox.",
            ["LUA_NOT_YET"] = "Lua is not supported yet. Remove the ACQO Lua Script components.",
            ["EMOTE_CLIP_REQUIRED"] = "Assign the emote animation clip.",
            ["EMOTE_NOT_HUMANOID"] = "Import the animation as Humanoid.",
            ["CLOTHING_SKIN_REQUIRED"] = "Clothing needs a Skinned Mesh Renderer.",
            ["FIT_REQUIRED"] = "Place the item on the avatar first (step 5, Try on).",
            ["TELEPORT_DESTINATION"] = "The teleport destination must be inside this content.",
            ["AUDIO_CLIP_REQUIRED"] = "Assign an audio clip to the Audio Zone.",
            ["MATERIAL_MISSING"] = "Assign a material to every mesh slot.",
        };

        [SerializeField] private int step;
        [SerializeField] private bool proMode;
        [SerializeField] private Choice choice;
        [SerializeField] private GameObject itemPrefab;
        [SerializeField] private string tagText = "";
        [SerializeField] private bool[] platformOn = { true, true, true, false };

        private AcqoWorld world;
        private AcqoValidationPolicy policy;
        private AcqoValidationReport report;
        private List<AcqoValidationIssue> dependencyIssues = new();
        private AcqoBuildResult build;
        private Texture2D thumbnail;
        private Vector2 scroll;
        private string status = "";
        private float uploadProgress = -1;
        private CancellationTokenSource uploadCancel;

        private bool IsWorld => choice == Choice.World;

        [MenuItem("ACQO Creator/Creator SDK", priority = 5)]
        public static void Open() => GetWindow<AcqoCreatorSdkWindow>("ACQO Creator SDK").Show();

        private void OnEnable()
        {
            minSize = new Vector2(440, 520);
            policy = FindPolicy();
            AcqoFittingRooms.Finished += OnFittingFinished;
        }

        private void OnDisable()
        {
            AcqoFittingRooms.Finished -= OnFittingFinished;
            uploadCancel?.Cancel();
        }

        private AcqoItem Item => !IsWorld && itemPrefab ? itemPrefab.GetComponent<AcqoItem>() : null;

        /// <summary>Wearables are tried on the ACQO avatar before they are built.</summary>
        private bool IsWearable => Item && Item.kind is AcqoItemKind.RigidWearable or AcqoItemKind.SkinnedClothing;

        /// <summary>A rigid wearable has to be placed on the avatar once; the game mounts it from that pose.</summary>
        private bool NeedsPlacement => Item && Item.kind == AcqoItemKind.RigidWearable && !Item.fitted;

        private void OnGUI()
        {
            DrawHeader();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.Space(6);
            switch (step)
            {
                case 0: DrawType(); break;
                case 1: DrawContent(); break;
                case 2: DrawInfo(); break;
                case 3: DrawCheck(); break;
                case FitStep: DrawFit(); break;
                case 5: DrawBuild(); break;
                default: DrawUpload(); break;
            }

            if (!string.IsNullOrEmpty(status))
                EditorGUILayout.HelpBox(status, MessageType.Info);
            EditorGUILayout.EndScrollView();
        }

        // ---------- header ----------
        private void DrawHeader()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("ACQO Creator SDK", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                IAcqoCreatorAccount account = AcqoCreatorAccounts.Current;
                GUILayout.Label(account != null && account.IsSignedIn ? "● " + account.AccountLabel : "Not signed in",
                    EditorStyles.miniLabel);
                proMode = GUILayout.Toolbar(proMode ? 1 : 0, new[] { "Simple", "Pro" },
                    EditorStyles.toolbarButton, GUILayout.Width(150)) == 1;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                for (int i = 0; i < Steps.Length; i++)
                {
                    using (new EditorGUI.DisabledScope(i > MaxReachableStep() || (i == FitStep && !IsWearable)))
                    {
                        Color previous = GUI.backgroundColor;
                        GUI.backgroundColor = i == step ? new Color(0.35f, 0.6f, 1f) : i < step ? new Color(0.45f, 0.85f, 0.55f) : previous;
                        if (GUILayout.Button(i == Steps.Length - 1 && AcqoCreatorAccounts.Current == null ? "7 Export" : Steps[i], EditorStyles.miniButton))
                            step = i;
                        GUI.backgroundColor = previous;
                    }
                }
            }
        }

        private int MaxReachableStep()
        {
            if (!HasContent()) return 1;
            if (report == null || !report.Passed || dependencyIssues.Count > 0) return 3;
            if (NeedsPlacement) return FitStep;
            if (build == null || !build.Succeeded) return 5;
            return 6;
        }

        private void Next(string label = "Next →", bool enabled = true)
        {
            EditorGUILayout.Space(8);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(!enabled))
                {
                    if (GUILayout.Button(label, GUILayout.Width(170), GUILayout.Height(26)))
                    {
                        step++;
                        if (step == FitStep && !IsWearable) step++;   // only wearables are tried on
                        if (step == 3) RunCheck();
                        GUI.FocusControl(null);
                    }
                }
            }
        }

        // ---------- 1 type ----------
        private void DrawType()
        {
            GUILayout.Label("What do you want to create?", EditorStyles.boldLabel);
            for (int row = 0; row < Choices.Length; row += 3)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    for (int col = row; col < row + 3 && col < Choices.Length; col++)
                    {
                        var (c, title, hint) = Choices[col];
                        Color previous = GUI.backgroundColor;
                        if (c == choice) GUI.backgroundColor = new Color(0.35f, 0.6f, 1f);
                        if (GUILayout.Button(title + "\n<size=10>" + hint + "</size>", RichButton(), GUILayout.Height(56)))
                            SelectChoice(c);
                        GUI.backgroundColor = previous;
                    }
                }
            }

            EditorGUILayout.HelpBox("No C# needed. Behaviour comes from ACQO components: Interactable, Seat, Teleport and Audio Zone.",
                MessageType.None);
            Next();
        }

        private void SelectChoice(Choice value)
        {
            if (value == choice) return;
            choice = value;
            itemPrefab = null;
            world = null;
            Invalidate();
        }

        // ---------- 2 content ----------
        private void DrawContent()
        {
            if (IsWorld)
            {
                GUILayout.Label("World in the open scene", EditorStyles.boldLabel);
                world ??= FindSceneWorld();
                world = (AcqoWorld)EditorGUILayout.ObjectField("ACQO World", world, typeof(AcqoWorld), true);
                if (!world && GUILayout.Button("Create ACQO World in this scene"))
                    world = CreateWorldRoot();
                if (world && string.IsNullOrEmpty(world.gameObject.scene.path))
                    EditorGUILayout.HelpBox("Save the scene first (File > Save).", MessageType.Warning);
            }
            else
            {
                GUILayout.Label("Item (prefab)", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                itemPrefab = (GameObject)EditorGUILayout.ObjectField("Prefab", itemPrefab, typeof(GameObject), false);
                if (EditorGUI.EndChangeCheck()) Invalidate();

                if (itemPrefab && !itemPrefab.GetComponent<AcqoItem>())
                {
                    EditorGUILayout.HelpBox("This prefab has no ACQO Item component.", MessageType.Warning);
                    if (GUILayout.Button("Add ACQO Item to this prefab"))
                        AddItemComponent(itemPrefab);
                }

                EditorGUILayout.Space(4);
                if (GUILayout.Button("Create item from the model selected in Project…"))
                    CreateItemFromSelection();
                EditorGUILayout.HelpBox("Drag an .fbx or .glb into the Project window, select it, then press the button. The SDK wraps it in an editable prefab.",
                    MessageType.None);

                AcqoItem item = itemPrefab ? itemPrefab.GetComponent<AcqoItem>() : null;
                if (item && item.ContentKind != ChoiceKind())
                {
                    EditorGUILayout.HelpBox($"The prefab type ({item.kind}) does not match your selection.", MessageType.Warning);
                    if (GUILayout.Button("Set the type to match"))
                        EditItem(i => i.kind = ChoiceItemKind());
                }

                if (choice is Choice.SkinnedClothing or Choice.RigidWearable)
                    DrawBaseAvatar();
            }

            Next(enabled: HasContent());
        }

        /// <summary>The ACQO base avatar: a model to build on in Blender and a reference to compare with here.</summary>
        private void DrawBaseAvatar()
        {
            bool clothing = choice == Choice.SkinnedClothing;
            EditorGUILayout.Space(8);
            GUILayout.Label("ACQO base avatar", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(clothing
                ? "Build your clothing on the ACQO base model in Blender and keep its armature (the bone names must stay the same). " +
                  "The game then fits it to every body: short, tall, slim or full."
                : "Rigid items are measured in metres on the avatar players see, which is 1.2 m tall. " +
                  "Add the avatar to the scene to judge the size of your item.", MessageType.None);
            if (!AcqoBaseAvatar.Available)
            {
                EditorGUILayout.HelpBox("This project has no ACQO base avatar.", MessageType.Warning);
                return;
            }

            if (GUILayout.Button("Save base model for Blender (.fbx)…"))
            {
                string result = AcqoBaseAvatar.SaveForBlender();
                if (result.Length > 0)
                    status = result;
                GUIUtility.ExitGUI();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add ACQO avatar to the scene"))
                {
                    AcqoBaseAvatar.AddToScene(gameSize: !clothing);
                    status = clothing
                        ? "The avatar is in the scene at the base model's size: clothing built on it lines up exactly."
                        : "The avatar is in the scene at its game size (1.2 m). It is for reference only and is never uploaded.";
                }
                using (new EditorGUI.DisabledScope(!itemPrefab))
                {
                    if (GUILayout.Button("Add my item to the scene"))
                    {
                        AcqoBaseAvatar.AddItemToScene(itemPrefab);
                        status = "Your item is in the scene at the same spot as the avatar. Changes you want to keep must be applied to the prefab.";
                    }
                }
            }
        }

        // ---------- 3 info ----------
        private void DrawInfo()
        {
            if (!HasContent()) { step = 1; return; }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope())
                {
                    if (IsWorld)
                    {
                        EditWorldField("World name", world.displayName, v => world.displayName = v);
                        EditWorldArea("Description", world.description, v => world.description = v);
                    }
                    else
                    {
                        AcqoItem item = itemPrefab.GetComponent<AcqoItem>();
                        string name = EditorGUILayout.TextField("Item name", item.displayName);
                        if (name != item.displayName) EditItem(i => i.displayName = name);
                        EditorGUILayout.LabelField("Description");
                        string description = EditorGUILayout.TextArea(item.description ?? "", GUILayout.Height(54));
                        if (description != item.description) EditItem(i => i.description = description);
                        if (choice == Choice.RigidWearable || choice == Choice.SkinnedClothing)
                        {
                            var category = (AcqoItemCategory)EditorGUILayout.EnumPopup("Slot", item.category);
                            if (category != item.category) EditItem(i => i.category = category);
                        }

                        if (choice == Choice.Emote)
                        {
                            var clip = (AnimationClip)EditorGUILayout.ObjectField("Animation", item.emote, typeof(AnimationClip), false);
                            if (clip != item.emote) EditItem(i => i.emote = clip);
                        }
                    }

                    string tags = EditorGUILayout.TextField("Tags (comma separated)", tagText);
                    if (tags != tagText)
                    {
                        tagText = tags;
                        string[] parsed = tagText.Split(',').Select(t => t.Trim()).Where(t => t.Length > 0).ToArray();
                        if (IsWorld) EditWorld(() => world.tags = parsed);
                        else EditItem(i => i.tags = parsed);
                    }

                    EditorGUILayout.LabelField("Distribution", "Free  ·  Market sales: coming soon");
                }

                using (new EditorGUILayout.VerticalScope(GUILayout.Width(120)))
                {
                    GUILayout.Label("Thumbnail", EditorStyles.miniBoldLabel);
                    Rect rect = GUILayoutUtility.GetRect(112, 112, GUILayout.Width(112));
                    EditorGUI.DrawRect(rect, new Color(0.1f, 0.1f, 0.1f));
                    if (thumbnail) GUI.DrawTexture(rect, thumbnail, ScaleMode.ScaleToFit);
                    if (GUILayout.Button("Capture preview")) CaptureThumbnail();
                    if (GUILayout.Button("Choose image…")) LoadThumbnailFile();
                }
            }

            Next("Run checks →");
        }

        // ---------- 4 check ----------
        private void DrawCheck()
        {
            if (!HasContent()) { step = 1; return; }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("ACQO requirements check", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Re-check", GUILayout.Width(80))) RunCheck();
            }

            if (report == null) RunCheck();
            if (!policy)
            {
                EditorGUILayout.HelpBox("This project has no validation policy, the list of shaders content may use.", MessageType.Error);
                if (GUILayout.Button("Create a policy that allows the project's lit shader"))
                {
                    policy = AcqoValidationPolicy.CreateDefaultAsset();
                    EditorGUIUtility.PingObject(policy);
                    RunCheck();
                    GUIUtility.ExitGUI();
                }
            }

            var all = new List<AcqoValidationIssue>(report.Issues);
            all.AddRange(dependencyIssues);
            if (all.Count == 0)
                EditorGUILayout.HelpBox("✓ All checks passed", MessageType.Info);

            foreach (AcqoValidationIssue issue in all)
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    string text = FriendlyMessages.TryGetValue(issue.Code, out string thai) ? thai : issue.Message;
                    if (proMode) text += $"\n<size=10>{issue.Code}: {issue.Message}</size>";
                    GUILayout.Label("✗ " + text, RichLabel());
                    if (issue.Context && GUILayout.Button("Show", GUILayout.Width(44)))
                        EditorGUIUtility.PingObject(issue.Context);
                    if (issue.Code == "SHADER_NOT_IN_POLICY" && issue.Context is Material material &&
                        GUILayout.Button("Auto-fix", GUILayout.Width(70)))
                        AutoFixShader(material);
                    if (issue.Code == "MESH_NOT_READABLE" && issue.Context is Mesh locked &&
                        GUILayout.Button("Auto-fix", GUILayout.Width(70)))
                    {
                        MakeReadable(locked);
                        GUIUtility.ExitGUI();
                    }
                    if (issue.Code == "COMPONENT_NOT_ALLOWED" && issue.Context is Component unsupported &&
                        GUILayout.Button("Remove", GUILayout.Width(70)))
                    {
                        RemoveComponent(unsupported);
                        GUIUtility.ExitGUI();
                    }
                }
            }

            foreach (AcqoValidationIssue warning in report.Warnings)
                EditorGUILayout.HelpBox(warning.Message, MessageType.Warning);

            EditorGUILayout.Space(6);
            AcqoPerformanceRank rank = report.Rank;
            EditorGUILayout.LabelField("Performance rank", AcqoPerformance.Label(rank), EditorStyles.boldLabel);
            if (proMode || !report.Passed)
            {
                EditorGUILayout.LabelField("Polygon", report.Triangles.ToString("N0"));
                EditorGUILayout.LabelField("Materials", report.Materials.ToString());
                EditorGUILayout.LabelField("Texture", EditorUtility.FormatBytes(report.TextureSourceBytes));
                if (report.RigBones > 0) EditorGUILayout.LabelField("Bones", report.RigBones.ToString());
                if (IsWorld) EditorGUILayout.LabelField("Lights", report.Lights.ToString());
                if (report.LuaScripts > 0) EditorGUILayout.LabelField("Lua scripts", report.LuaScripts.ToString());
            }

            Next("Go to Build →", report.Passed && dependencyIssues.Count == 0 && rank != AcqoPerformanceRank.VeryPoor);
        }

        // ---------- 5 try on ----------
        private void DrawFit()
        {
            AcqoItem item = Item;
            if (!item || !IsWearable) { step = 5; return; }
            bool rigid = item.kind == AcqoItemKind.RigidWearable;
            GUILayout.Label("Try on the ACQO avatar", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(rigid
                ? "Opens the game with your item on the ACQO avatar. Place it where it belongs, try every body type " +
                  "(short, tall, slim, full) and walk around. The game keeps your placement on every body."
                : "Opens the game with your clothing on the ACQO avatar. It follows the bones and every body type " +
                  "(short, tall, slim, full) automatically: try them all and walk around.", MessageType.None);

            if (rigid)
            {
                if (item.fitted)
                {
                    Vector3 p = item.fitPosition;
                    EditorGUILayout.HelpBox($"✓ Placement saved · position ({p.x:0.00}, {p.y:0.00}, {p.z:0.00}) m · size {item.fitScale:0.00}×", MessageType.Info);
                }
                else
                    EditorGUILayout.HelpBox("Not placed yet. Place the item on the avatar once before building.", MessageType.Warning);
            }

            IAcqoFittingRoom room = AcqoFittingRooms.Current;
            if (room == null)
            {
                // No game avatar in this project: the creator places the item in avatar space by hand.
                EditorGUILayout.HelpBox(rigid
                    ? "This project has no avatar to try items on. Model the item where it sits on a 1.2 m avatar " +
                      "standing at the origin (feet at 0, facing +Z), then use the prefab's own placement."
                    : "This project has no avatar to try items on. Clothing follows the avatar's bones, so it needs no placement.",
                    MessageType.Info);
                if (rigid && GUILayout.Button(item.fitted ? "Use the prefab's placement again" : "Use the prefab's placement", GUILayout.Height(26)))
                {
                    Transform root = item.transform;
                    item.fitted = true;
                    item.fitPosition = root.localPosition;
                    item.fitRotation = root.localEulerAngles;
                    item.fitScale = Mathf.Max(0.01f, root.localScale.x);
                    EditorUtility.SetDirty(item);
                    AssetDatabase.SaveAssetIfDirty(itemPrefab);
                    build = null;
                }
            }
            using (new EditorGUI.DisabledScope(room == null || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button(item.fitted || !rigid ? "▶ Try on avatar again" : "▶ Try on avatar", GUILayout.Height(30)))
                {
                    TryOn(room);
                    GUIUtility.ExitGUI();
                }
            }
            if (proMode && rigid && item.fitted && GUILayout.Button("Clear saved placement"))
            {
                item.fitted = false;
                EditorUtility.SetDirty(item);
                AssetDatabase.SaveAssetIfDirty(itemPrefab);
                build = null;
            }

            Next("Build →", !NeedsPlacement);
        }

        /// <summary>Builds the item for this computer only and opens the fitting room in Play Mode.</summary>
        private void TryOn(IAcqoFittingRoom room)
        {
            RunCheck();
            if (report == null || !report.Passed || dependencyIssues.Count > 0)
            {
                step = 3;
                return;
            }

            AcqoBuildResult trial;
            try
            {
                EditorUtility.DisplayProgressBar("ACQO Creator SDK", "Preparing the fitting room…", 0.3f);
                trial = AcqoBundleBuilder.Build(AssetDatabase.GetAssetPath(itemPrefab), report, Item.displayName, policy,
                    new[] { AcqoBuildPlatform.Windows });
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            build = null;   // the trial build is never the one that is uploaded
            if (!trial.Succeeded)
            {
                status = "Could not prepare the item: " + (trial.Issues.Count > 0
                    ? trial.Issues[0].Message
                    : trial.Platforms.Count > 0 ? trial.Platforms[0].Message : "the build failed.");
                return;
            }

            try
            {
                status = "";
                room.Open(itemPrefab, trial);
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException)
            {
                status = exception.Message;
            }
        }

        private void OnFittingFinished(GameObject prefab, bool saved)
        {
            if (prefab != itemPrefab)
                return;
            RunCheck();   // the prefab changed (and "5 Try on" stays reachable only with a passed check)
            step = FitStep;
            status = saved ? "Fit saved. Next: Build." : "The fitting room was closed without saving.";
            Repaint();
        }

        // ---------- 6 build ----------
        private void DrawBuild()
        {
            GUILayout.Label("Build AssetBundle", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Default: Windows · Android · iOS (WebGL off). Change as needed.", MessageType.None);
            var values = (AcqoBuildPlatform[])Enum.GetValues(typeof(AcqoBuildPlatform));
            for (int i = 0; i < values.Length; i++)
            {
                bool installed = AcqoBundleBuilder.IsInstalled(values[i]);
                using (new EditorGUILayout.HorizontalScope())
                {
                    platformOn[i] = EditorGUILayout.ToggleLeft(values[i].ToString(), platformOn[i], GUILayout.Width(110));
                    AcqoPlatformBuild result = build?.Platforms.Find(p => p.Platform == values[i]);
                    string note = result != null ? (result.Built ? "✓ " : "✗ ") + result.Message
                        : installed ? "" : "Module not installed (Unity Hub > Add modules)";
                    GUILayout.Label(note, EditorStyles.miniLabel);
                }
            }

            if (build != null)
            {
                foreach (AcqoValidationIssue issue in build.Issues)
                    EditorGUILayout.HelpBox(FriendlyMessages.TryGetValue(issue.Code, out string t) ? t : issue.Message, MessageType.Error);
                if (build.Succeeded)
                {
                    EditorGUILayout.HelpBox("✓ Build finished · no scripts or DLLs in the bundle", MessageType.Info);
                    if (proMode && GUILayout.Button("Show output folder"))
                        EditorUtility.RevealInFinder(Path.Combine(build.OutputDirectory, AcqoBundleBuilder.ManifestFile));
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!platformOn.Any(p => p)))
                {
                    if (GUILayout.Button("Build selected", GUILayout.Height(26)))
                        RunBuild(values);
                }
            }

            Next(AcqoCreatorAccounts.Current == null ? "Export →" : "Upload →", build != null && build.Succeeded);
        }

        // ---------- 7 upload ----------
        private void DrawUpload()
        {
            IAcqoCreatorAccount account = AcqoCreatorAccounts.Current;
            if (account == null)
            {
                DrawExport();
                return;
            }
            GUILayout.Label("Upload to ACQO", EditorStyles.boldLabel);

            if (!account.IsSignedIn)
            {
                EditorGUILayout.HelpBox("Sign in to your ACQO account to upload.", MessageType.Info);
                if (GUILayout.Button("Sign in")) account.OpenSignIn();
                return;
            }

            if (build?.Manifest?.bundles == null)
            {
                // The build result does not survive a script recompile.
                EditorGUILayout.HelpBox("Build the item again before uploading (step 6).", MessageType.Info);
                return;
            }

            EditorGUILayout.LabelField("Account", account.AccountLabel);
            EditorGUILayout.LabelField("Platforms", string.Join(", ", build.Manifest.bundles.Select(b => b.platform)));
            EditorGUILayout.HelpBox("After upload, the server re-checks everything (hashes, scripts/DLLs, shaders, performance budget), then sends it to an admin for approval.",
                MessageType.None);
            if (uploadProgress >= 0)
            {
                Rect rect = GUILayoutUtility.GetRect(18, 18, GUILayout.ExpandWidth(true));
                EditorGUI.ProgressBar(rect, uploadProgress, $"{uploadProgress:P0}");
            }

            using (new EditorGUI.DisabledScope(uploadProgress >= 0 && uploadProgress < 1))
            {
                if (GUILayout.Button("Upload", GUILayout.Height(28)))
                    Upload(account);
            }
        }

        /// <summary>No account connected: save a signed copy anyone can load with AcqoBundleLoader.</summary>
        private void DrawExport()
        {
            GUILayout.Label("Export", EditorStyles.boldLabel);
            if (build?.Manifest?.bundles == null || !build.Succeeded)
            {
                EditorGUILayout.HelpBox("Build the content again before exporting (step 6).", MessageType.Info);
                return;
            }
            EditorGUILayout.HelpBox("Saves the bundles, a signed manifest and the public key to a folder. A game that trusts " +
                "that key can verify and load the content with AcqoBundleLoader. The private key stays in this project's " +
                "UserSettings folder. Trust it for testing only.", MessageType.None);
            EditorGUILayout.LabelField("Platforms", string.Join(", ", build.Manifest.bundles.Select(b => b.platform)));
            EditorGUILayout.LabelField("Signing key", AcqoLocalSigning.HasKey ? AcqoLocalSigning.PublicKey().keyId : "Made on first export");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Export to folder…", GUILayout.Height(28)))
                {
                    string folder = EditorUtility.SaveFolderPanel("Export ACQO content", EditorPrefs.GetString("Acqo.Creator.ExportFolder", ""), "");
                    if (!string.IsNullOrEmpty(folder))
                    {
                        EditorPrefs.SetString("Acqo.Creator.ExportFolder", folder);
                        try
                        {
                            int count = AcqoContentExport.Export(build, folder);
                            status = $"Exported {count} bundle(s) to {folder}";
                            EditorUtility.RevealInFinder(Path.Combine(folder, AcqoContentExport.SignedManifestFile));
                        }
                        catch (Exception exception)
                        {
                            status = "Export failed: " + exception.Message;
                        }
                    }
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("Show build folder", GUILayout.Height(28), GUILayout.Width(150)))
                    EditorUtility.RevealInFinder(build.OutputDirectory);
            }
            if (proMode && AcqoLocalSigning.HasKey && GUILayout.Button("Make a new signing key"))
            {
                if (EditorUtility.DisplayDialog("New signing key", "Content exported with the old key will no longer verify " +
                    "against the new public key. Continue?", "Make new key", "Cancel"))
                {
                    AcqoLocalSigning.ResetKey();
                    status = "New key: " + AcqoLocalSigning.PublicKey().keyId;
                }
            }
        }

        private async void Upload(IAcqoCreatorAccount account)
        {
            uploadCancel?.Cancel();
            uploadCancel = new CancellationTokenSource();
            uploadProgress = 0;
            status = "Uploading…";
            try
            {
                var progress = new Progress<float>(p => { uploadProgress = p; Repaint(); });
                AcqoUploadReceipt receipt = await account.UploadAsync(new AcqoUploadRequest
                {
                    Manifest = build.Manifest,
                    BuildDirectory = build.OutputDirectory,
                    Description = IsWorld ? world.description : itemPrefab.GetComponent<AcqoItem>().description,
                    Category = IsWorld ? "" : itemPrefab.GetComponent<AcqoItem>().category.ToString().ToLowerInvariant(),
                    Tags = IsWorld ? world.tags : itemPrefab.GetComponent<AcqoItem>().tags,
                    ThumbnailPng = thumbnail ? thumbnail.EncodeToPNG() : null
                }, progress, uploadCancel.Token);
                uploadProgress = 1;
                status = $"Uploaded · status: {receipt.Status} {receipt.Message}";
            }
            catch (OperationCanceledException)
            {
                uploadProgress = -1;
                status = "Upload cancelled.";
            }
            catch (Exception exception)
            {
                uploadProgress = -1;
                status = "Upload failed: " + exception.Message;
            }

            Repaint();
        }

        // ---------- actions ----------
        private void RunCheck()
        {
            policy = policy ? policy : FindPolicy();
            if (IsWorld)
            {
                report = AcqoValidator.Validate(world, policy);
                dependencyIssues = world && !string.IsNullOrEmpty(world.gameObject.scene.path)
                    ? AcqoDependencyScanner.Scan(world.gameObject.scene.path, AcqoContentKind.World, policy)
                    : new List<AcqoValidationIssue>();
            }
            else
            {
                AcqoItem item = itemPrefab ? itemPrefab.GetComponent<AcqoItem>() : null;
                report = AcqoValidator.Validate(item, policy);
                dependencyIssues = item
                    ? AcqoDependencyScanner.Scan(AssetDatabase.GetAssetPath(itemPrefab), report.Kind, policy)
                    : new List<AcqoValidationIssue>();
            }

            build = null;
        }

        private void RunBuild(AcqoBuildPlatform[] values)
        {
            RunCheck();
            if (!report.Passed || dependencyIssues.Count > 0)
            {
                step = 3;
                return;
            }

            if (IsWorld && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            string path = IsWorld ? world.gameObject.scene.path : AssetDatabase.GetAssetPath(itemPrefab);
            string name = IsWorld ? world.displayName : itemPrefab.GetComponent<AcqoItem>().displayName;
            var platforms = values.Where((_, i) => platformOn[i]).ToArray();
            try
            {
                EditorUtility.DisplayProgressBar("ACQO Creator SDK", "Building bundles…", 0.3f);
                build = AcqoBundleBuilder.Build(path, report, name, policy, platforms);
                if (build.Succeeded && thumbnail)
                    File.WriteAllBytes(Path.Combine(build.OutputDirectory, "thumbnail.png"), thumbnail.EncodeToPNG());
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        /// <summary>Removes a component the check rejected: from the prefab file for items, from the
        /// open scene (with Undo) for worlds.</summary>
        private void RemoveComponent(Component component)
        {
            string name = ObjectNames.NicifyVariableName(component.GetType().Name);
            if (EditorUtility.IsPersistent(component))
            {
                GameObject root = component.transform.root.gameObject;
                Object.DestroyImmediate(component, true);
                if (component)
                {
                    status = $"Could not remove {name}: another component on the object needs it. Remove that one first.";
                    return;
                }
                PrefabUtility.SavePrefabAsset(root);
            }
            else
            {
                Undo.DestroyObjectImmediate(component);
                if (component)
                {
                    status = $"Could not remove {name}: another component on the object needs it. Remove that one first.";
                    return;
                }
            }

            status = $"Removed {name}.";
            RunCheck();
        }

        /// <summary>Turns on Read/Write for the model a clothing mesh comes from (needed to follow body shapes).</summary>
        private void MakeReadable(Mesh mesh)
        {
            string path = AssetDatabase.GetAssetPath(mesh);
            if (AssetImporter.GetAtPath(path) is ModelImporter importer)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
                status = "Read/Write is on for " + Path.GetFileName(path) + ".";
                RunCheck();
            }
            else
                status = "This mesh is not from a model file. Turn on Read/Write where it was made, or re-export it as FBX.";
        }

        private void AutoFixShader(Material material)
        {
            Shader target = policy && policy.shaders != null
                ? policy.shaders.Select(r => r?.shader).FirstOrDefault(s => s)
                : null;
            if (!target)
            {
                status = "The policy has no allowed shader.";
                return;
            }

            string path = AssetDatabase.GetAssetPath(material);
            if (AssetDatabase.IsSubAsset(material) || !path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
            {
                status = "This material is embedded in the model file. Select the model and use Extract Materials in the Inspector first.";
                return;
            }

            Undo.RecordObject(material, "ACQO auto-fix shader");
            material.shader = target;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            status = $"Changed {material.name} to {target.name}.";
            RunCheck();
        }

        private void CaptureThumbnail()
        {
            const int size = 512;
            if (!IsWorld && itemPrefab)
            {
                var preview = new PreviewRenderUtility();
                try
                {
                    GameObject instance = preview.InstantiatePrefabInScene(itemPrefab);
                    Bounds bounds = new(instance.transform.position, Vector3.zero);
                    foreach (Renderer r in instance.GetComponentsInChildren<Renderer>())
                        bounds.Encapsulate(r.bounds);
                    float distance = Mathf.Max(bounds.extents.magnitude, 0.1f) / Mathf.Tan(15f * Mathf.Deg2Rad);
                    preview.camera.fieldOfView = 30f;
                    preview.camera.nearClipPlane = 0.01f;
                    preview.camera.farClipPlane = distance * 4f;
                    preview.camera.transform.position = bounds.center + new Vector3(0.35f, 0.2f, 1f).normalized * distance;
                    preview.camera.transform.LookAt(bounds.center);
                    preview.camera.clearFlags = CameraClearFlags.SolidColor;
                    preview.camera.backgroundColor = new Color(0.17f, 0.2f, 0.3f);
                    preview.lights[0].intensity = 1.2f;
                    preview.lights[0].transform.rotation = Quaternion.Euler(30, 30, 0);
                    preview.BeginStaticPreview(new Rect(0, 0, size, size));
                    preview.Render(true);
                    thumbnail = preview.EndStaticPreview();
                }
                finally
                {
                    preview.Cleanup();
                }
            }
            else if (SceneView.lastActiveSceneView && SceneView.lastActiveSceneView.camera)
            {
                Camera camera = SceneView.lastActiveSceneView.camera;
                var rt = RenderTexture.GetTemporary(size, size, 24);
                RenderTexture previousTarget = camera.targetTexture;
                RenderTexture previousActive = RenderTexture.active;
                try
                {
                    camera.targetTexture = rt;
                    camera.Render();
                    RenderTexture.active = rt;
                    thumbnail = new Texture2D(size, size, TextureFormat.RGB24, false);
                    thumbnail.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    thumbnail.Apply();
                }
                finally
                {
                    camera.targetTexture = previousTarget;
                    RenderTexture.active = previousActive;
                    RenderTexture.ReleaseTemporary(rt);
                }
            }

            status = thumbnail ? "Thumbnail captured." : "Capture failed. Open a Scene view first.";
        }

        private void LoadThumbnailFile()
        {
            string path = EditorUtility.OpenFilePanel("Choose thumbnail", "", "png,jpg,jpeg");
            if (string.IsNullOrEmpty(path)) return;
            var texture = new Texture2D(2, 2);
            if (texture.LoadImage(File.ReadAllBytes(path)) && texture.width <= 2048 && texture.height <= 2048)
                thumbnail = texture;
            else
                status = "Use a PNG or JPG up to 2048×2048.";
        }

        // ---------- helpers ----------
        private bool HasContent() => IsWorld ? world : itemPrefab && itemPrefab.GetComponent<AcqoItem>();

        private void Invalidate()
        {
            report = null;
            dependencyIssues = new List<AcqoValidationIssue>();
            build = null;
            thumbnail = null;
            tagText = "";
            if (step > 1) step = 1;
        }

        private AcqoContentKind ChoiceKind() => IsWorld ? AcqoContentKind.World : AcqoAllowList.ToContentKind(ChoiceItemKind());

        private AcqoItemKind ChoiceItemKind() => choice switch
        {
            Choice.SkinnedClothing => AcqoItemKind.SkinnedClothing,
            Choice.Decor => AcqoItemKind.Decor,
            Choice.HeldItem => AcqoItemKind.HeldItem,
            Choice.Emote => AcqoItemKind.Emote,
            _ => AcqoItemKind.RigidWearable
        };

        private void EditItem(Action<AcqoItem> change)
        {
            AcqoItem item = itemPrefab.GetComponent<AcqoItem>();
            Undo.RecordObject(item, "ACQO item info");
            change(item);
            EditorUtility.SetDirty(item);
            AssetDatabase.SaveAssetIfDirty(itemPrefab);
            report = null;
        }

        private void EditWorld(Action change)
        {
            Undo.RecordObject(world, "ACQO world info");
            change();
            EditorUtility.SetDirty(world);
            EditorSceneManager.MarkSceneDirty(world.gameObject.scene);
            report = null;
        }

        private void EditWorldField(string label, string value, Action<string> set)
        {
            string next = EditorGUILayout.TextField(label, value);
            if (next != value) EditWorld(() => set(next));
        }

        private void EditWorldArea(string label, string value, Action<string> set)
        {
            EditorGUILayout.LabelField(label);
            string next = EditorGUILayout.TextArea(value ?? "", GUILayout.Height(54));
            if (next != value) EditWorld(() => set(next));
        }

        private void AddItemComponent(GameObject prefab)
        {
            string path = AssetDatabase.GetAssetPath(prefab);
            GameObject contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var item = contents.AddComponent<AcqoItem>();
                item.kind = ChoiceItemKind();
                item.displayName = prefab.name;
                PrefabUtility.SaveAsPrefabAsset(contents, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }

            Invalidate();
            step = 1;
        }

        private void CreateItemFromSelection()
        {
            var model = Selection.activeObject as GameObject;
            if (!model || !EditorUtility.IsPersistent(model))
            {
                status = "Select a model file (.fbx / .glb) in the Project window first.";
                return;
            }

            string folder = "Assets/ACQO Content";
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder("Assets", "ACQO Content");
            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{model.name}.prefab");

            var root = new GameObject(model.name);
            try
            {
                var inner = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                inner.transform.localPosition = Vector3.zero;
                var item = root.AddComponent<AcqoItem>();
                item.kind = ChoiceItemKind();
                item.displayName = model.name;
                // Unpack so the item does not depend on the model's import-time prefab.
                PrefabUtility.UnpackPrefabInstance(inner, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                itemPrefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }

            Invalidate();
            step = 1;
            status = $"Created {path}.";
            EditorGUIUtility.PingObject(itemPrefab);
        }

        private static AcqoWorld FindSceneWorld()
        {
            var scene = EditorSceneManager.GetActiveScene();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var found = root.GetComponent<AcqoWorld>();
                if (found) return found;
            }

            return null;
        }

        private static AcqoWorld CreateWorldRoot()
        {
            var root = new GameObject("ACQO World");
            Undo.RegisterCreatedObjectUndo(root, "Create ACQO World");
            var created = root.AddComponent<AcqoWorld>();
            created.displayName = EditorSceneManager.GetActiveScene().name;
            var spawn = new GameObject("Spawn Point");
            spawn.transform.SetParent(root.transform, false);
            spawn.AddComponent<AcqoSpawnPoint>();
            EditorSceneManager.MarkSceneDirty(root.scene);
            return created;
        }

        private static AcqoValidationPolicy FindPolicy()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(AcqoValidationPolicy)))
            {
                var found = AssetDatabase.LoadAssetAtPath<AcqoValidationPolicy>(AssetDatabase.GUIDToAssetPath(guid));
                if (found) return found;
            }

            return null;
        }

        private static GUIStyle richButton, richLabel;
        private static GUIStyle RichButton() => richButton ??= new GUIStyle(GUI.skin.button) { richText = true, wordWrap = true };
        private static GUIStyle RichLabel() => richLabel ??= new GUIStyle(EditorStyles.label) { richText = true, wordWrap = true };
    }
}
