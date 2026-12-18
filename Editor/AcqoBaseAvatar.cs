using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Acqo.Creator.Editor
{
    /// <summary>
    /// The ACQO base avatar for creators: save the model to build clothing on in Blender, and drop a
    /// reference copy into the scene to compare an item with. The game project says where the model is
    /// (<see cref="Register"/>); the reference is tagged EditorOnly, so it is never built or uploaded.
    /// </summary>
    public static class AcqoBaseAvatar
    {
        private const string ReferenceName = "ACQO Avatar (reference)";
        public const string ReferenceObjectName = ReferenceName;

        public static string ModelPath { get; private set; }
        /// <summary>How tall the avatar stands in the game, in metres.</summary>
        public static float GameHeight { get; private set; } = 1.2f;
        public static bool Available => !string.IsNullOrEmpty(ModelPath) && File.Exists(ModelPath);

        /// <summary>
        /// Raised after the reference avatar was added or re-sized. The game project uses it to add the
        /// avatar's cloth colliders, so creators see what cloth physics will collide with.
        /// </summary>
        public static event Action<GameObject> ReferencePlaced;

        public static void Register(string modelAssetPath, float gameHeight)
        {
            ModelPath = modelAssetPath;
            if (gameHeight > 0f)
                GameHeight = gameHeight;
        }

        [MenuItem("ACQO Creator/Base Avatar/Save Model for Blender (.fbx)…", priority = 20)]
        private static void SaveMenu() => Debug.Log("[ACQO Creator] " + SaveForBlender());

        [MenuItem("ACQO Creator/Base Avatar/Add to Scene (base model size)", priority = 21)]
        private static void AddBaseMenu() => AddToScene(false);

        [MenuItem("ACQO Creator/Base Avatar/Add to Scene (game size, 1.2 m)", priority = 22)]
        private static void AddGameMenu() => AddToScene(true);

        [MenuItem("ACQO Creator/Base Avatar/Save Model for Blender (.fbx)…", true)]
        [MenuItem("ACQO Creator/Base Avatar/Add to Scene (base model size)", true)]
        [MenuItem("ACQO Creator/Base Avatar/Add to Scene (game size, 1.2 m)", true)]
        private static bool HasModel() => Available;

        /// <summary>Asks where to save the base model and copies it there. Returns a line for the status bar.</summary>
        public static string SaveForBlender()
        {
            if (!Available)
                return "This project has no ACQO base avatar.";
            string folder = EditorPrefs.GetString("Acqo.Creator.BaseAvatarFolder", "");
            string target = EditorUtility.SaveFilePanel("Save the ACQO base avatar", folder, "ACQO_Avatar_Base", "fbx");
            if (string.IsNullOrEmpty(target))
                return "";
            try
            {
                File.Copy(ModelPath, target, true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return "Could not save the model: " + exception.Message;
            }
            EditorPrefs.SetString("Acqo.Creator.BaseAvatarFolder", Path.GetDirectoryName(target));
            EditorUtility.RevealInFinder(target);
            return "Saved " + Path.GetFileName(target) + ". In Blender: File > Import > FBX.";
        }

        /// <summary>
        /// Puts the reference avatar in the open scene (or re-sizes the one already there) and selects it.
        /// Base size lines up with clothing modelled on the saved model; game size shows how big a rigid
        /// item is on the avatar players see.
        /// </summary>
        public static GameObject AddToScene(bool gameSize)
        {
            var model = Available ? AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) : null;
            if (model == null)
                return null;
            GameObject avatar = GameObject.Find(ReferenceName);
            if (avatar == null)
            {
                avatar = (GameObject)PrefabUtility.InstantiatePrefab(model);
                avatar.name = ReferenceName;
                avatar.tag = "EditorOnly";   // stripped from every build, world bundles included
                Undo.RegisterCreatedObjectUndo(avatar, "Add ACQO avatar");
            }
            else
                Undo.RecordObject(avatar.transform, "Resize ACQO avatar");

            avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            avatar.transform.localScale = Vector3.one;
            if (gameSize && TryBounds(avatar, out Bounds bounds) && bounds.size.y > 0.0001f)
            {
                float scale = GameHeight / bounds.size.y;
                avatar.transform.localScale = Vector3.one * scale;
                avatar.transform.position = new Vector3(0f, -bounds.min.y * scale, 0f);   // soles on the ground
            }
            try
            {
                ReferencePlaced?.Invoke(avatar);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            EditorSceneManager.MarkSceneDirty(avatar.scene);
            Selection.activeGameObject = avatar;
            if (SceneView.lastActiveSceneView != null)
                SceneView.lastActiveSceneView.FrameSelected();
            return avatar;
        }

        /// <summary>Puts the creator's item prefab in the scene at the origin, next to the reference.</summary>
        public static GameObject AddItemToScene(GameObject prefab)
        {
            if (prefab == null)
                return null;
            foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (PrefabUtility.GetCorrespondingObjectFromSource(root) == prefab)
                {
                    Selection.activeGameObject = root;
                    return root;
                }
            }
            var item = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            item.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Undo.RegisterCreatedObjectUndo(item, "Add item to scene");
            Selection.activeGameObject = item;
            return item;
        }

        private static bool TryBounds(GameObject root, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (any)
                    bounds.Encapsulate(renderer.bounds);
                else
                    bounds = renderer.bounds;
                any = true;
            }
            return any;
        }
    }
}
