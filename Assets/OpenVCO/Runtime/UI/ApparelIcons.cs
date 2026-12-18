using System;
using System.Collections.Generic;
using OpenVCO.Rendering;
using OpenVCO.World;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OpenVCO.UI
{
    // Some original item cards share the male Photo even when the female model looks
    // entirely different. Keep that ID in saves and on the wire. Prefer a matching 0.70
    // sprite when one exists, otherwise draw just the garment from the player's install.
    internal static class ApparelIcons
    {
        static readonly Dictionary<int, Sprite> Cache = new Dictionary<int, Sprite>();

        internal static int Cut(IDictionary<string, object> item, int photo)
        {
            if (photo < 190431 || photo > 191981 || !Core.ClientConfig.Current.Is070) return 0;
            string key = UiText.Str(item, "Name");
            // 191356 repeats the black plate instead of depicting the green one.
            if (photo == 191356 && key == "IDName_XZB001083") return 3403160;
            if (photo == 191356 && key == "IDName_XZB001084") return 3403159;
            if (!key.StartsWith("ZZB001", StringComparison.Ordinal) || key.Length != 9 ||
                !int.TryParse(key.Substring(3), out int n)) return 0;
            if (n >= 1773 && n <= 1794 && photo >= 190431 && photo <= 190440) return photo + 10;
            if (n >= 1101 && n <= 1122 && photo >= 191859 && photo <= 191862) return 3403196 + photo - 191858;
            if (n >= 1269 && n <= 1290 && photo >= 191915 && photo <= 191918) return 3403224 + photo - 191914;
            if (n >= 1437 && n <= 1458 && photo >= 191971 && photo <= 191974) return 3403252 + photo - 191970;
            if (n >= 1605 && n <= 1626 && photo >= 191943 && photo <= 191946) return 3403238 + photo - 191942;
            if (n == 1846 && photo == 191970) return 3403253;
            if (n == 1500 && photo == 191981) return 4003160;
            return 0;
        }

        internal static Sprite Get(int cut)
        {
            if (cut < 1000000) return VcoUi.Sprites.Icon(cut);
            if (Cache.TryGetValue(cut, out var cached)) return cached;
            Sprite icon = null;
            try { icon = Render(cut); }
            catch (Exception e) { Debug.LogWarning($"[OpenVCO] Cannot draw clothing icon {cut}: {e.Message}"); }
            return Cache[cut] = icon;
        }

        static Sprite Render(int model)
        {
            const int size = 96, layer = 30;
            var factory = ActorFactory.Instance;
            var data = factory.LoadApparel(model == 3403159 ? 3001001 : 3001002, model);
            if (data == null || !data.Drawable) return null;
            var stage = new GameObject("Apparel thumbnail");
            stage.transform.position = Vector3.down * 3200;
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
            var baked = new Mesh();
            Texture2D texture = null;
            try
            {
                var actor = factory.Instantiate(data, stage.transform);
                if (actor.TryGetComponent(out ActorAnimator anim))
                {
                    EntityView.PlayStanding(anim, 0);
                    if (anim.CurrentClip != null) anim.Overlay(anim.CurrentClip, 0, 1);
                }
                if (model >= 4000000) actor.transform.localRotation = Quaternion.Euler(18, -22, 0);
                bool any = false;
                var bounds = new Bounds();
                foreach (var renderer in actor.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    renderer.gameObject.layer = layer;
                    renderer.BakeMesh(baked);
                    foreach (var v in baked.vertices)
                    {
                        var p = renderer.transform.TransformPoint(v);
                        if (!any) bounds = new Bounds(p, Vector3.zero);
                        else bounds.Encapsulate(p);
                        any = true;
                    }
                }
                if (!any || bounds.size.y < .01f) return null;
                var camera = new GameObject("Apparel camera").AddComponent<Camera>();
                camera.enabled = false;
                camera.transform.SetParent(stage.transform, false);
                camera.transform.SetPositionAndRotation(bounds.center + Vector3.forward * 3, Quaternion.Euler(0, 180, 0));
                camera.orthographic = true;
                camera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y) * 1.06f;
                camera.nearClipPlane = .05f;
                camera.farClipPlane = 6;
                camera.cullingMask = 1 << layer;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(9, 21, 65, 255);
                camera.targetTexture = target;
                camera.Render();
                camera.targetTexture = null;
                RenderTexture.active = target;
                texture = new Texture2D(size, size, TextureFormat.RGB24, true) { name = "Clothing " + model };
                texture.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                texture.Apply();
                var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
                texture = null;
                return sprite;
            }
            finally
            {
                stage.SetActive(false);
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                if (texture != null) Object.Destroy(texture);
                Object.Destroy(baked);
                Object.Destroy(stage);
            }
        }
    }
}
