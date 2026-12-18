using HullBreach.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace HullBreach.Editor
{
    /// <summary>
    /// MVP_PLAN Phase 8.4, scoped narrowly: puts the first batch of
    /// generated art to actual use. NOT a full UI/UX pass (that's
    /// still real Phase 8 scope per GameBootstrap's own doc comment --
    /// MainMenu.unity stays an unused stub, out of scope here too).
    ///
    /// Dive gets a 2-icon corner HUD (see DiveHud's doc comment for why
    /// only 2 of the 3 generated icons are wired in). The Lobby backdrop
    /// that used to live here is now part of the real front end, see
    /// MenuScaffolder and HullBreach.UI.MainMenuView.
    /// </summary>
    public static class UiScaffolder
    {
        private const string AlarmIconPath = "Assets/Art/Generated/UI/icon_alarm.png";
        private const string CommsIconPath = "Assets/Art/Generated/UI/icon_comms_distortion.png";

        [MenuItem("Tools/Hull Breach/Build Dive HUD")]
        public static void BuildDiveHud()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Dive.unity");

            GameObject existing = GameObject.Find("DiveHudCanvas");
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            Texture2D alarmIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(AlarmIconPath);
            Texture2D commsIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(CommsIconPath);
            if (alarmIcon == null || commsIcon == null)
            {
                Debug.LogError("UiScaffolder: generated UI icon art not found -- run this after the art pass lands.");
                return;
            }

            GameObject canvasGo = new("DiveHudCanvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasGo.AddComponent<CanvasScaler>();
            canvasGo.AddComponent<GraphicRaycaster>();

            RawImage alarmImage = BuildCornerIcon(canvasGo.transform, "AlarmIcon", alarmIcon, new Vector2(-16f, -16f));
            RawImage commsImage = BuildCornerIcon(canvasGo.transform, "CommsDistortionIcon", commsIcon, new Vector2(-16f, -80f));

            DiveHud hud = canvasGo.AddComponent<DiveHud>();
            var so = new SerializedObject(hud);
            so.FindProperty("_alarmIcon").objectReferenceValue = alarmImage;
            so.FindProperty("_commsIcon").objectReferenceValue = commsImage;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("UiScaffolder: Dive HUD built (alarm + comms-distortion icons, top-right corner).");
        }

        private static RawImage BuildCornerIcon(Transform parent, string name, Texture2D texture, Vector2 anchoredPosition)
        {
            GameObject go = new(name);
            go.transform.SetParent(parent, false);
            RawImage image = go.AddComponent<RawImage>();
            image.texture = texture;
            Color c = image.color;
            c.a = 0f; // DiveHud drives alpha every frame -- starts invisible, not a flash-on-load.
            image.color = c;

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = new Vector2(48f, 48f);
            return image;
        }
    }
}
