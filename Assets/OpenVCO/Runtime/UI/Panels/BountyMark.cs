using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>"Show on map" of a bounty sheet: one mark on the scene map (the target's own scene) or the sea chart (the
    /// ship, or the port of the land target's city), until that map is closed.</summary>
    public static class BountyMark
    {
        public static string Name { get; private set; }
        static int _scene, _chart;
        static Vector2 _spot, _chartSpot;

        public static void Show(GameUi ui, string name, int scene, Vector2 spot, int chart, Vector2 chartSpot)
        {
            Name = name;
            _scene = scene; _spot = spot;
            _chart = chart; _chartSpot = chartSpot;
            int here = UiData.Client?.World.SceneId ?? 0;
            // the world map scenes have a sea chart, every other scene its scene map
            if (scene == here && here / 1000 != 1000) { ui.Panel<WorldMapPanel>().Hide(); ui.Panel<SceneMapPanel>().Show(); }
            else { ui.Panel<SceneMapPanel>().Hide(); ui.Panel<WorldMapPanel>().Show(); }
        }

        public static void Clear() => Name = null;

        /// <summary>The chart the mark is on (0 = none).</summary>
        public static int Chart => Name != null ? _chart : 0;

        public static bool OnScene(int scene, out Vector2 at) { at = _spot; return Name != null && scene == _scene; }
        public static bool OnChart(int chart, out Vector2 at) { at = _chartSpot; return Name != null && chart == _chart; }

        /// <summary>The mark: the maps' destination ring in red, with the name beside it.</summary>
        public static RectTransform Make(Transform parent, Vector2 anchor)
        {
            var img = UiKit.Image(parent, "bountyMark", 0, 0, 29, 29, UiStyle.Destination, new Color(1f, 0.32f, 0.22f), false);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            var label = UiKit.Label(rt, 32, 6, 220, 18, "", 14, new Color32(255, 226, 170, 255), TextAnchor.MiddleLeft, "name");
            label.gameObject.AddComponent<UnityEngine.UI.Outline>().effectColor = Color.black;
            rt.gameObject.SetActive(false);
            return rt;
        }

        public static void Place(RectTransform rt, bool on, Vector2 position)
        {
            if (rt == null) return;
            if (rt.gameObject.activeSelf != on) rt.gameObject.SetActive(on);
            if (!on) return;
            rt.anchoredPosition = position;
            rt.SetAsLastSibling();
            var t = rt.GetComponentInChildren<UnityEngine.UI.Text>();
            if (t != null && t.text != Name) t.text = Name;
        }
    }
}
