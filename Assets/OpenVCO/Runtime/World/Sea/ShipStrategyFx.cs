using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The sea stance of a ship (property MarineStrategy, set by the Navigation stunts) drawn on its hull as 0.70 draws it
    /// (GameProj.dll FUN_1007d730, called from the property handlers of DSeaRole, DSeaPlayer and DSeaNPC: own, other players'
    /// and NPC ships in the offshore and high-sea scenes; the world-map classes DOcean* have no such code):
    /// <list type="bullet">
    /// <item>1 Alert (US_ATTACK): resource\models\jiebei.drm (the dunPai shield planes) and sound 0x117 (SE5279);</item>
    /// <item>2 Pursuit (US_CHASE): resource\models\zhuiji.drm (zt-glow streaks) and sound 0x116 (SE5278);</item>
    /// <item>3 Full speed (US_SPEEDUP): resource\models\quansu.drm (zt-pt planes) and sound 0x115 (SE5277);</item>
    /// <item>0: the model is released.</item>
    /// </list>
    /// The model is drawn motiveblend at the hull's "halo" label, scaled by shipinfo.ini ShipSize, follows the ship every frame
    /// (FUN_1007de.. : halo matrix x ship matrix, FUN_1008f650) and loops for as long as the stance lasts (FUN_1008fd60 wraps the
    /// clip time). The sound plays once when the stance starts.
    /// </summary>
    public sealed class ShipStrategyFx : MonoBehaviour
    {
        /// <summary>MarineStrategy value -> (model file under MODELS, sound number SE5000 + n).</summary>
        static readonly Dictionary<int, (string Model, int Sound)> Stances = new Dictionary<int, (string, int)>
        {
            [1] = ("jiebei.drm", 0x117),
            [2] = ("zhuiji.drm", 0x116),
            [3] = ("quansu.drm", 0x115),
        };

        /// <summary>Last stance heard per object id: a ship rebuilt (new sails, damage) keeps its stance without a second sound.</summary>
        static readonly Dictionary<int, int> Heard = new Dictionary<int, int>();

        EntityView _view;
        int _shown;
        Transform _anchor;
        GameObject _fx;

        /// <summary>The stance whose model is on the hull now (QA).</summary>
        public int Shown => _fx != null ? _shown : 0;
        /// <summary>The effect object (QA), null when none.</summary>
        public GameObject Effect => _fx;

        public static void Attach(GameObject entityRoot)
        {
            if (entityRoot != null && entityRoot.GetComponent<ShipStrategyFx>() == null) entityRoot.AddComponent<ShipStrategyFx>();
        }

        public static int Strategy(Dictionary<string, object> props)
        {
            if (props == null || !props.TryGetValue("MarineStrategy", out object v) || v == null) return 0;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); } catch (Exception) { return 0; }
        }

        void Update()
        {
            if (_view == null) _view = GetComponent<EntityView>();
            var ship = _view != null ? _view.Ship : null;
            int stance = _view != null && _view.Entity != null ? Strategy(_view.Entity.Properties) : 0;
            if (ship == null || ship.Sinking || !Stances.ContainsKey(stance)) stance = 0;
            var anchor = ship != null && ship.Model != null ? (ship.Model.Halo != null ? ship.Model.Halo : ship.Model.transform) : null;
            if (stance == _shown && anchor == _anchor && (stance == 0 || _fx != null)) return;
            if (_fx != null) Destroy(_fx);
            _fx = null;
            _shown = stance;
            _anchor = anchor;
            int id = _view != null && _view.Entity != null ? _view.Entity.Id : 0;
            if (stance == 0 || anchor == null) { if (stance == 0) Heard.Remove(id); return; }
            var (model, sound) = Stances[stance];
            string file = VcoAssets.Instance.Locator.FindModel(model);
            if (file == null) { Debug.LogWarning("[OpenVCO] ship stance model " + model + " missing"); return; }
            var holder = new GameObject("stance " + stance + " " + model);
            holder.transform.SetParent(anchor, false);
            float size = ship.Model.ShipSize > 0.01f ? ship.Model.ShipSize : 1f;
            holder.transform.localScale = Vector3.one * size;
            if (DrmEffect.Build(file, new List<string> { "effect\\", "particles\\" }, holder.transform, loop: true) == null) { Destroy(holder); return; }
            _fx = holder;
            if (!Heard.TryGetValue(id, out int before) || before != stance)
            {
                Heard[id] = stance;
                Audio.VcoAudio.Effect(sound, transform.position, transform);
            }
        }

        void OnDestroy()
        {
            if (_fx != null) Destroy(_fx);
        }
    }
}
