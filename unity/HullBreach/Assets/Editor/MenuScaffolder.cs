using HullBreach.Networking;
using HullBreach.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace HullBreach.Editor
{
    /// <summary>
    /// Builds the front end: the UI Toolkit panel settings and the UiAssets bundle under
    /// Resources (which MainMenuView and LoadingScreen load at runtime), bumps the menu art
    /// to full resolution, and swaps the Lobby scene's old OnGUI debug panel and uGUI backdrop
    /// for MainMenuView. Safe to run again.
    /// </summary>
    public static class MenuScaffolder
    {
        private const string LogoPath = "Assets/Art/Generated/Menu/hull_breach_logo.png";
        private const string BackgroundPath = "Assets/Art/Generated/Menu/menu_background.jpg";
        private const string StylePath = "Assets/UI/HullBreach.uss";
        private const string ThemePath = "Assets/UI/HullBreachTheme.tss";
        private const string PanelPath = "Assets/UI/HullBreachPanel.asset";
        private const string BundlePath = "Assets/Resources/HullBreachUi.asset";

        [MenuItem("Tools/Hull Breach/Build Front End")]
        public static void Build()
        {
            FullRes(BackgroundPath);
            FullRes(LogoPath);

            PanelSettings panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, PanelPath);
            }

            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0.5f;
            panel.sortingOrder = 0;
            panel.clearColor = false;
            EditorUtility.SetDirty(panel);

            UiAssets bundle = AssetDatabase.LoadAssetAtPath<UiAssets>(BundlePath);
            if (bundle == null)
            {
                bundle = ScriptableObject.CreateInstance<UiAssets>();
                AssetDatabase.CreateAsset(bundle, BundlePath);
            }

            bundle.Panel = panel;
            bundle.Style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            bundle.Background = AssetDatabase.LoadAssetAtPath<Texture2D>(BackgroundPath);
            bundle.Logo = AssetDatabase.LoadAssetAtPath<Texture2D>(LogoPath);
            EditorUtility.SetDirty(bundle);
            AssetDatabase.SaveAssets();

            if (panel.themeStyleSheet == null || bundle.Style == null || bundle.Background == null || bundle.Logo == null)
            {
                Debug.LogError($"MenuScaffolder: missing asset (theme={panel.themeStyleSheet != null}, style={bundle.Style != null}, bg={bundle.Background != null}, logo={bundle.Logo != null}).");
            }

            WireLobby();
            Debug.Log("MenuScaffolder: front end built.");
        }

        private static void FullRes(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer == null)
            {
                return;
            }

            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }

        private static void WireLobby()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity");

            GameObject backdrop = GameObject.Find("LobbyBackdropCanvas");
            if (backdrop != null)
            {
                Object.DestroyImmediate(backdrop);
            }

            LobbyConnector connector = Object.FindFirstObjectByType<LobbyConnector>();
            if (connector == null)
            {
                Debug.LogError("MenuScaffolder: no LobbyConnector in Lobby.unity, run the network scaffolder first.");
                return;
            }

            GameObject go = connector.gameObject;
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go); // the deleted LobbyDebugUI

            MainMenuView menu = go.GetComponent<MainMenuView>();
            if (menu == null)
            {
                menu = go.AddComponent<MainMenuView>();
            }
            var so = new SerializedObject(menu);
            so.FindProperty("_connector").objectReferenceValue = connector;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
