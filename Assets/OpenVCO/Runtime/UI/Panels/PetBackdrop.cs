using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>Light between the pet window's blue backdrop and its transparent model preview.
    /// One UI mesh, in preview coordinates, so it also works without the optional dlgPet artwork.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PetBackdrop : MaskableGraphic
    {
        float _nextFrame;

        protected override void Awake()
        {
            base.Awake();
            useLegacyMeshGeneration = false;
            raycastTarget = false;
        }

        void Update()
        {
            if (Time.unscaledTime < _nextFrame) return;
            _nextFrame = Time.unscaledTime + 1f / 30f;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float time = Time.unscaledTime;
            // Each shaft slowly turns about its own source above the preview.
            for (int i = 0; i < 5; i++)
            {
                float phase = time * (0.45f + 0.06f * i) + 2.4f * i;
                float source = 0.36f + 0.07f * i;
                float end = 0.18f + 0.16f * i + 0.065f * Mathf.Sin(phase);
                float width = i % 2 == 0 ? 0.11f : 0.055f;
                float strength = 0.11f + 0.06f * Mathf.Cos(phase * 1.7f);
                Shaft(mesh, rect, source, end, width, strength);
            }

            // Offset the cycles so points drift upwards independently. A few
            // brighten into four-point glints. All fade before reaching an edge.
            for (int i = 0; i < 44; i++)
            {
                float cycle = Mathf.Repeat(i * 0.381966f + time * (0.028f + (i % 7) * 0.005f), 1f);
                float x = 0.06f + 0.88f * Mathf.Repeat(i * 0.754878f, 1f) + 0.018f * Mathf.Sin(time + i);
                float pulse = 0.5f + 0.5f * Mathf.Sin(time * (1.6f + i % 4 * 0.46f) + i * 2.3f);
                float flare = i % 3 == 0 ? Mathf.Pow(pulse, 8) : 0f;
                float fade = Mathf.Clamp01(8f * Mathf.Min(cycle, 1f - cycle));
                var point = new Vector2(rect.xMin + rect.width * x, rect.yMin + rect.height * cycle);
                Glint(mesh, point, 0.85f + 0.65f * pulse, flare, fade * (0.28f + 0.62f * pulse));
            }
        }

        static void Shaft(VertexHelper mesh, Rect rect, float source, float end, float width, float strength)
        {
            const int columns = 9;
            for (int row = 0; row <= 5; row++)
            {
                float depth = row / 5f;
                float center = Mathf.Lerp(source, end, depth);
                float radius = width * (0.4f + 0.6f * depth);
                float intensity = strength * (1f - depth * depth);
                for (int col = 0; col < columns; col++)
                {
                    float u = col / 4f - 1f;
                    float falloff = 1f - u * u;
                    float x = rect.xMin + (center + u * radius) * rect.width;
                    float y = rect.yMax - depth * rect.height;
                    int n = mesh.currentVertCount;
                    mesh.AddVert(new Vector3(x, y), new Color(0.20f, 0.62f, 1f, intensity * falloff * falloff), Vector2.zero);
                    if (row == 0 || col == 0) continue;
                    mesh.AddTriangle(n - columns - 1, n - columns, n);
                    mesh.AddTriangle(n - columns - 1, n, n - 1);
                }
            }
        }

        static void Glint(VertexHelper mesh, Vector2 center, float size, float flare, float alpha)
        {
            int start = mesh.currentVertCount;
            Color light = new Color(0.80f, 0.94f, 1f, alpha);
            mesh.AddVert(center, light, Vector2.zero);
            light.a = 0;
            for (int i = 0; i < 8; i++)
            {
                float angle = -i * Mathf.PI / 4;
                float r = i % 2 == 0 ? size + 3.8f * flare : size * 0.7f;
                mesh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r, light, Vector2.zero);
            }
            for (int i = 0; i < 8; i++) mesh.AddTriangle(start, start + i + 1, start + (i + 1) % 8 + 1);
        }
    }
}
