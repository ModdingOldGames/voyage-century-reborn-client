using OpenVCO.Core;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// A storm adrift on the world map (server SeaWorld.Storms), object 4000259: the player's own 0.70 particle systems
    /// blackcloud, blackcloud_flash and blackcloud_light at the size the original gives them, over a dark patch of sea with a
    /// pale rim that shows by day and at dusk how far the storm reaches. The cloud hangs beside the ships' height and the patch
    /// lies on the water, so names and ships stay readable. The flashes follow SET DISPLAY "Lightning flashes"; the patch is
    /// drawn even with particles switched off, since the storm is a danger to be seen.
    /// </summary>
    public sealed class StormCloud : MonoBehaviour
    {
        public const int Model = 4000259;
        /// <summary>The storm scenes of the 0.70 client; the server uses the first (SeaWorld.Storms).</summary>
        public const int FirstScene = 1900003, LastScene = 1900005;
        /// <summary>The server's StormRules.Radius: a ship this near is taken into the storm.</summary>
        const float Reach = 4.5f;
        /// <summary>Height of the cloud over the chart (HEIGHT of ini/objects/4000259.ini).</summary>
        const float Height = 1.8f;
        const float Forever = 86400f;

        static Texture2D _patchTex;
        static Mesh _patchMesh;
        static Material _patchMat;
        GameObject _cloud, _flash;
        float _nextLook;

        public static bool Is(OpenVCO.Client.World.Entity e) => e != null && EntityView.ModelOf(e) == Model;

        public static void Attach(Transform parent)
        {
            var go = new GameObject("storm");
            go.transform.SetParent(parent, false);
            go.AddComponent<StormCloud>().Build();
        }

        void Build()
        {
            var patch = new GameObject("storm patch", typeof(MeshFilter), typeof(MeshRenderer));
            patch.transform.SetParent(transform, false);
            patch.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            patch.GetComponent<MeshFilter>().sharedMesh = PatchMesh();
            var r = patch.GetComponent<MeshRenderer>();
            r.sharedMaterial = PatchMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            Look();
        }

        void Update()
        {
            if (Time.time < _nextLook) return;
            Look();
        }

        // the settings may change while the storm is in sight
        void Look()
        {
            _nextLook = Time.time + 1f;
            var at = transform.position + Vector3.up * Height;
            if (_cloud == null) _cloud = ParticleFx.Spawn("blackcloud", at, Quaternion.identity, 1f, transform, Forever);
            bool flashes = ClientConfig.Current.LightningFlashes;
            if (flashes && _flash == null)
            {
                _flash = new GameObject("lightning");
                _flash.transform.SetParent(transform, false);
                foreach (string name in new[] { "blackcloud_flash", "blackcloud_light", "blackcloud_light1" })
                    ParticleFx.Spawn(name, at, Quaternion.identity, 1f, _flash.transform, Forever);
            }
            else if (!flashes && _flash != null) { Destroy(_flash); _flash = null; }
        }

        static Material PatchMaterial()
        {
            if (_patchMat != null) return _patchMat;
            _patchMat = new Material(Shader.Find("OpenVCO/Particle")) { name = "storm patch" };
            _patchMat.SetTexture("_BaseMap", PatchTexture());
            return _patchMat;
        }

        static Mesh PatchMesh()
        {
            if (_patchMesh != null) return _patchMesh;
            const float h = Reach * 1.15f;
            _patchMesh = new Mesh { name = "storm patch" };
            _patchMesh.vertices = new[] { new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h) };
            _patchMesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            _patchMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            _patchMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _patchMesh.RecalculateBounds();
            return _patchMesh;
        }

        static Texture2D PatchTexture()
        {
            if (_patchTex != null) return _patchTex;
            const int n = 128;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float ragged = (Mathf.PerlinNoise(x * 0.09f + 3f, y * 0.09f + 7f) - 0.5f) * 0.12f;
                    float d = Mathf.Sqrt(u * u + v * v) * 1.15f + ragged; // 1 = Reach
                    float rim = Mathf.Clamp01(1f - Mathf.Abs(d - 0.97f) / 0.07f);
                    float dark = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - d) / 0.35f)) * 0.55f;
                    float alpha = Mathf.Max(dark, rim * 0.42f);
                    var c = Color.Lerp(new Color(0.06f, 0.08f, 0.11f), new Color(0.80f, 0.85f, 0.90f), rim);
                    c.a = alpha;
                    px[y * n + x] = c;
                }
            _patchTex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "storm patch", wrapMode = TextureWrapMode.Clamp };
            _patchTex.SetPixels32(px);
            _patchTex.Apply();
            return _patchTex;
        }
    }
}
