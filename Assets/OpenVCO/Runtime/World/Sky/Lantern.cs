using System.Collections.Generic;
using System.Threading.Tasks;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;
using OpenVCO.Game;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// A faint warm light round the player's own character where a dungeon is really dark. Ours, not 0.70's (owner's decision
    /// of 26 December 2026): 0.70 painted some dungeons almost black and has no such light. Which maps and which places is
    /// measured from the painted light (DarkGround; list in docs/dungeon-lantern.md); taverns, churches, towns, open land
    /// and rooms never have it.
    /// No Unity light but one term of the scenery shader (SceneUnlit, _VcoLantern): it falls on painted floors and walls
    /// only, so monsters, players and loot look as they do without it; it casts no shadow, takes no lamp's place and is the
    /// same with dynamic lighting off and at every quality level.
    /// </summary>
    public sealed class Lantern : MonoBehaviour
    {
        const float Height = 2.6f, FadeSeconds = 1.5f, LookEvery = 0.2f;

        static readonly int At = Shader.PropertyToID("_VcoLantern");
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
        static Lantern _instance;
        /// <summary>QA (AgentBridge "lantern off"): for pictures and timing with and without.</summary>
        public static bool Enabled = true;

        DarkGround _ground;
        float _gain = 1f;
        int _version;

        /// <summary>The walls and floors of Goree are painted several times darker than those of the Crete maze: the same light
        /// is not seen on them (coordinator, December 26, 2026: one could not find the way to the wardens).</summary>
        static float Gain(int sceneId) => sceneId == 1038020 ? 3f : 1f;

        /// <summary>A little light on all walls and floors, by day and night (linear, 1 = the bare texture): in Goree the corridor
        /// ahead could not be told from its walls, and a light round the player alone does not show the way.</summary>
        static float Everywhere(int sceneId) => sceneId == 1038020 ? 0.3f : 0f;
        static readonly int EverywhereId = Shader.PropertyToID("_VcoDungeonLight");
        float _level, _want, _nextLook;

        static Lantern Ensure()
        {
            if (_instance == null) _instance = new GameObject("[OpenVCO Lantern]").AddComponent<Lantern>();
            return _instance;
        }

        /// <summary>Another scene: the light is out until its ground is measured.</summary>
        public static void Clear()
        {
            if (_instance == null) return;
            _instance._version++;
            _instance._ground = null;
            _instance._level = _instance._want = 0f;
            Shader.SetGlobalVector(At, Vector4.zero);
            Shader.SetGlobalFloat(EverywhereId, 0f);
        }

        /// <summary>A scene was built, or took another hour's painted light: measures its ground on a worker thread.</summary>
        public static async void Measure(int sceneId, SceneDefinition scene, GameObject root)
        {
            if (root == null || RoomFile.IsRoom(sceneId) || !WeatherProfile.IsIndoors(scene, sceneId) || !SceneBuilder.WiderThanARoom(sceneId)) return;
            var walk = root.GetComponentInChildren<WalkSurface>(true);
            if (walk == null || walk.Model == null) return;
            var painted = new List<GmModel>();
            foreach (var b in root.GetComponentsInChildren<BakedLight>(true)) if (b.TimeOfDay == 0) painted.Add(b.Model);
            if (painted.Count == 0) return;
            Shader.SetGlobalFloat(EverywhereId, Everywhere(sceneId));
            var me = Ensure();
            int version = ++me._version;
            var walkModel = walk.Model;
            try
            {
                var ground = await Task.Run(() =>
                {
                    var g = new DarkGround();
                    foreach (var m in painted) g.Add(m);
                    g.Judge(walkModel);
                    return g;
                });
                if (me == null || version != me._version) return;
                me._ground = ground;
                me._gain = Gain(sceneId);
                Debug.Log(System.FormattableString.Invariant($"[OpenVCO] scene {sceneId}: {ground.Share:P0} of the ground is dark, mean light {ground.Mean:0.000}{(ground.IsDarkMap ? ", lantern" : "")}"));
            }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO] lantern: " + e.Message); }
        }

        void LateUpdate()
        {
            var self = WorldController.Instance != null ? WorldController.Instance.SelfTransform : null;
            bool on = Enabled && self != null && _ground != null && _ground.IsDarkMap;
            if (!on) _want = 0f;
            else if (Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + LookEvery;
                var p = self.position;
                // (no painted ground near, on a bridge or in the air: as before)
                if (_ground.At(new System.Numerics.Vector3(p.x, p.y, p.z)) is float light) _want = DarkGround.Need(light);
            }
            if (_level == 0f && _want == 0f) return;
            _level = Mathf.MoveTowards(_level, _want, Time.deltaTime / FadeSeconds);
            if (self == null) _level = 0f;
            var at = self != null ? self.position : Vector3.zero;
            Shader.SetGlobalVector(At, new Vector4(at.x, at.y + Height, at.z, _gain * Mathf.SmoothStep(0f, 1f, _level)));
        }

        public static string Describe()
        {
            if (_instance == null) return "lantern: no dungeon measured yet";
            var g = _instance._ground;
            var self = WorldController.Instance != null ? WorldController.Instance.SelfTransform : null;
            string here = "-";
            if (g != null && self != null && g.At(new System.Numerics.Vector3(self.position.x, self.position.y, self.position.z)) is float light) here = light.ToString("0.000", Inv);
            return "lantern " + (Enabled ? "on" : "off") + " map " + (g == null ? "not measured" : g.Share.ToString("0.00", Inv) + " dark, mean " + g.Mean.ToString("0.000", Inv) + (g.IsDarkMap ? "" : " (bright)"))
                + " here " + here + " want " + _instance._want.ToString("0.00", Inv) + " level " + _instance._level.ToString("0.00", Inv);
        }
    }
}
