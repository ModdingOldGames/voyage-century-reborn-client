using System;
using System.Collections.Generic;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>The 0.70 telescope effect on the exploring ship.</summary>
    public sealed class DiscoveryExpeditionView : MonoBehaviour
    {
        Func<EntityView> _ship;
        Transform _telescope;

        public void Begin(Func<EntityView> ship) => _ship = ship;

        void LateUpdate()
        {
            if (_telescope) return;
            var ship = _ship?.Invoke();
            if (!ship) return;
            _telescope = new GameObject("Discovery telescope").transform;
            _telescope.SetParent(ship.transform, false);
            _telescope.localPosition = Vector3.up * 0.52f;

            string file = VcoAssets.Instance.Locator.FindModel("effect/wangYuanJing.gm");
            if (file != null)
            {
                try
                {
                    ObjectEffects.Build(file, new List<string> { "effect", "particles" }, "wangYuanJing", _telescope, technic: 10);
                }
                catch (Exception e) { Debug.LogWarning($"[OpenVCO] discovery telescope: {e.Message}"); }
            }
        }

        void OnDestroy()
        {
            if (_telescope) Destroy(_telescope.gameObject);
        }
    }
}
