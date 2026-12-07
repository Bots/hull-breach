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
    /// Lobby gets a backdrop (background + logo) behind the existing
    /// LobbyDebugUI's OnGUI panel -- OnGUI always draws on top of
    /// regular Canvas/3D rendering, so the functional debug UI is
    /// completely untouched, just no longer floating over a blank
    /// scene. Dive gets a 2-icon corner HUD (see DiveHud's doc comment
    /// for why only 2 of the 3 generated icons are wired in).
    /// </summary>
    public static class UiScaffolder
    {
        private const string LogoPath = "Assets/Art/Generated/Menu/hull_breach_logo.png";
        private const string BackgroundPath = "Assets/Art/Generated/Menu/menu_background.jpg";
        private const string AlarmIconPath = "Assets/Art/Generated/UI/icon_alarm.png";
        private const string CommsIconPath = "Assets/Art/Generated/UI/icon_comms_distortion.png";

        [MenuItem("Tools/Hull Breach/Build Lobby Backdrop")]
        public static void BuildLobbyBackdrop()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity");

            GameObject existing = GameObject.Find("LobbyBackdropCanvas");
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            Texture2D background = AssetDatabase.LoadAssetAtPath<Texture2D>(BackgroundPath);
            Texture2D logo = AssetDatabase.LoadAssetAtPath<Texture2D>(LogoPath);
            if (background == null || logo == null)
            {
                Debug.LogError("UiScaffolder: generated Menu art not found -- run this after the art pass lands.");
                return;
            }

            GameObject canvasGo = new("LobbyBackdropCanvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Draws behind everything else by default (lowest sort order,
            // and OnGUI always renders after Canvas regardless of sort
            // order anyway) -- explicit anyway so intent is clear.
            canvas.sortingOrder = -100;
            canvasGo.AddComponent<CanvasScaler>();
            canvasGo.AddComponent<GraphicRaycaster>();

            GameObject bgGo = new("Background");
            bgGo.transform.SetParent(canvasGo.transform, false);
            RawImage bgImage = bgGo.AddComponent<RawImage>();
            bgImage.texture = background;
            RectTransform bgRect = bgGo.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            GameObject logoGo = new("Logo");
            logoGo.transform.SetParent(canvasGo.transform, false);
            RawImage logoImage = logoGo.AddComponent<RawImage>();
            logoImage.texture = logo;
            RectTransform logoRect = logoGo.GetComponent<RectTransform>();
            logoRect.anchorMin = new Vector2(0.5f, 1f);
            logoRect.anchorMax = new Vector2(0.5f, 1f);
            logoRect.pivot = new Vector2(0.5f, 1f);
            logoRect.anchoredPosition = new Vector2(0f, -24f);
            const float logoAspect = 2720f / 1530f;
            const float logoWidth = 420f;
            logoRect.sizeDelta = new Vector2(logoWidth, logoWidth / logoAspect);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("UiScaffolder: Lobby backdrop built (background + logo behind the existing debug UI).");
        }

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
