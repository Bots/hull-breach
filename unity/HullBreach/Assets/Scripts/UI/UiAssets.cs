using UnityEngine;
using UnityEngine.UIElements;

namespace HullBreach.UI
{
    /// <summary>
    /// Everything the front end (menu, crew lobby, loading screens) needs, in one asset under
    /// Resources so screens can be spawned from code in any scene without scene wiring.
    /// Built by HullBreach.Editor.MenuScaffolder.
    /// </summary>
    public class UiAssets : ScriptableObject
    {
        public PanelSettings Panel;
        public StyleSheet Style;
        public Texture2D Background;
        public Texture2D Logo;

        // The logo PNG is mostly transparent padding; this is the lettering's bounds in UV space.
        public static readonly Rect LogoUv = new(0.035f, 1f - 0.64f, 0.93f, 0.28f);

        private static UiAssets _loaded;

        public static UiAssets Load()
        {
            if (_loaded == null)
            {
                _loaded = Resources.Load<UiAssets>("HullBreachUi");
            }

            return _loaded;
        }

        /// <summary>A UIDocument on its own GameObject, drawn at the given sort order, with our stylesheet on its root.</summary>
        public static UIDocument Document(string name, int sortingOrder, out VisualElement root, Transform parent = null)
        {
            UiAssets a = Load();
            var go = new GameObject(name);
            go.SetActive(false);
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            var doc = go.AddComponent<UIDocument>();
            PanelSettings panel = a.Panel;
            if (sortingOrder != (int)panel.sortingOrder)
            {
                panel = Object.Instantiate(a.Panel); // a separate panel so it can sit above the menu
                panel.sortingOrder = sortingOrder;
            }

            doc.panelSettings = panel;
            go.SetActive(true);
            root = new VisualElement { name = name };
            root.AddToClassList("hb-root");
            root.styleSheets.Add(a.Style);
            doc.rootVisualElement.Add(root);
            doc.rootVisualElement.pickingMode = PickingMode.Ignore;
            return doc;
        }

        public static Label Text(string text, params string[] classes)
        {
            var l = new Label(text);
            foreach (string c in classes)
            {
                l.AddToClassList(c);
            }

            return l;
        }

        public static VisualElement Box(params string[] classes)
        {
            var v = new VisualElement();
            foreach (string c in classes)
            {
                v.AddToClassList(c);
            }

            return v;
        }
    }
}
