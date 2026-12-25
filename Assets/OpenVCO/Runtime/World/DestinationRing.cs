using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>The cyan target ring the original draws on the ground (or sea) where a move click lands; it shrinks and
    /// fades out in about a second.</summary>
    public sealed class DestinationRing : MonoBehaviour
    {
        MeshRenderer _renderer;
        Material _mat;
        float _born = -10f;
        const float Life = 1.1f;

        public static DestinationRing Create()
        {
            var go = new GameObject("[OpenVCO DestinationRing]");
            var r = go.AddComponent<DestinationRing>();
            go.AddComponent<MeshFilter>().sharedMesh = RingMesh(0.42f, 0.5f, 48);
            r._renderer = go.AddComponent<MeshRenderer>();
            r._mat = new Material(Shader.Find("OpenVCO/Particle")) { name = "destination ring" };
            r._mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            r._mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            r._renderer.sharedMaterial = r._mat;
            r._renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            return r;
        }

        static Material _shared;
        /// <summary>The ring's glowing material, for marks that stay.</summary>
        internal static Material Glow()
        {
            if (_shared) return _shared;
            _shared = new Material(Shader.Find("OpenVCO/Particle")) { name = "ground mark" };
            _shared.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _shared.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            return _shared;
        }

        internal static Mesh RingMesh(float inner, float outer, int segments)
        {
            var v = new Vector3[segments * 2];
            var c = new Color[segments * 2];
            var uv = new Vector2[segments * 2];
            var t = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v[i * 2] = d * inner; v[i * 2 + 1] = d * outer;
                c[i * 2] = new Color(0.3f, 1f, 1f, 1f); c[i * 2 + 1] = new Color(0.3f, 1f, 1f, 0.15f);
                uv[i * 2] = new Vector2(0.5f, 0.5f); uv[i * 2 + 1] = new Vector2(0.5f, 0.5f);
                int n = (i + 1) % segments;
                t[i * 6] = i * 2; t[i * 6 + 1] = n * 2; t[i * 6 + 2] = i * 2 + 1;
                t[i * 6 + 3] = n * 2; t[i * 6 + 4] = n * 2 + 1; t[i * 6 + 5] = i * 2 + 1;
            }
            var m = new Mesh { name = "ring", vertices = v, colors = c, uv = uv, triangles = t };
            m.RecalculateBounds();
            return m;
        }

        public void Show(Vector3 p)
        {
            transform.position = p + Vector3.up * 0.06f;
            _born = Time.time;
            gameObject.SetActive(true);
        }

        void Update()
        {
            float age = Time.time - _born;
            if (age > Life) { gameObject.SetActive(false); return; }
            float k = age / Life;
            float s = Mathf.Lerp(1.6f, 0.6f, k);
            transform.localScale = new Vector3(s, 1, s);
            _mat.SetColor("_BaseColor", new Color(1, 1, 1, 1f - k));
            _renderer.enabled = !OpenVCO.UI.VcoUi.HudHidden;
            var c = _renderer.GetComponent<MeshFilter>().sharedMesh.colors;
            float a = 1f - k;
            for (int i = 0; i < c.Length; i++) c[i].a = (i % 2 == 0 ? 1f : 0.15f) * a;
            _renderer.GetComponent<MeshFilter>().sharedMesh.colors = c;
        }
    }
}
