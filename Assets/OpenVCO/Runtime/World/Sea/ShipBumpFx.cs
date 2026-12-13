using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// The ram glow of a ship while its Bumping property is set (the server sets it for 2 s when the ram strikes, server
    /// ClientSession.SeaRam.cs / SeaWorld.Ram.cs): 0.70 resource\models\zhuangji1.drm for 1 and zhuangji2.drm for 2, drawn
    /// like the stance models of ShipStrategyFx (at the hull's halo label, scaled by shipinfo.ini ShipSize, looping while the
    /// state lasts). The blow itself (splinters, "bump" SpecialEffect with its sound) comes as a 3DA effect on the rammed ship.
    /// </summary>
    public sealed class ShipBumpFx : MonoBehaviour
    {
        EntityView _view;
        int _shown;
        Transform _anchor;
        GameObject _fx;

        /// <summary>The Bumping value whose model is on the hull now (QA).</summary>
        public int Shown => _fx != null ? _shown : 0;

        public static void Attach(GameObject entityRoot)
        {
            if (entityRoot != null && entityRoot.GetComponent<ShipBumpFx>() == null) entityRoot.AddComponent<ShipBumpFx>();
        }

        static int Bumping(Dictionary<string, object> props)
        {
            if (props == null || !props.TryGetValue("Bumping", out object v) || v == null) return 0;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); } catch (Exception) { return 0; }
        }

        void Update()
        {
            if (_view == null) _view = GetComponent<EntityView>();
            var ship = _view != null ? _view.Ship : null;
            int state = _view != null && _view.Entity != null ? Bumping(_view.Entity.Properties) : 0;
            if (ship == null || ship.Sinking || state < 0 || state > 2) state = 0;
            var anchor = ship != null && ship.Model != null ? (ship.Model.Halo != null ? ship.Model.Halo : ship.Model.transform) : null;
            if (state == _shown && anchor == _anchor && (state == 0 || _fx != null)) return;
            if (_fx != null) Destroy(_fx);
            _fx = null;
            _shown = state;
            _anchor = anchor;
            if (state == 0 || anchor == null) return;
            string model = state == 2 ? "zhuangji2.drm" : "zhuangji1.drm";
            string file = VcoAssets.Instance.Locator.FindModel(model);
            if (file == null) { Debug.LogWarning("[OpenVCO] ram model " + model + " missing"); return; }
            var holder = new GameObject("bumping " + model);
            holder.transform.SetParent(anchor, false);
            float size = ship.Model.ShipSize > 0.01f ? ship.Model.ShipSize : 1f;
            holder.transform.localScale = Vector3.one * size;
            if (DrmEffect.Build(file, new List<string>(), holder.transform, loop: true) == null) { Destroy(holder); return; }
            _fx = holder;
        }

        void OnDestroy()
        {
            if (_fx != null) Destroy(_fx);
        }
    }
}
