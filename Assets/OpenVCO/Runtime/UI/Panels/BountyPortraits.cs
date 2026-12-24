using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>
    /// The portraits on the wanted posters: each target's own 0.70 model (monster or ship) stands once before the Codex'
    /// preview camera and is redrawn as brown ink - outline, tone and a fine hatching - with nothing where the paper shows.
    /// The pictures are made one after another from the player's install and kept for the session.
    /// </summary>
    public sealed class BountyPortraits : MonoBehaviour
    {
        public const int Size = 256;
        /// <summary>A model that is not there in this time leaves its poster without a portrait.</summary>
        const float Patience = 5f;
        /// <summary>The empty background, brighter than any lit model, so the model's cover can be told from it (HDR texture).</summary>
        const float Glare = 4f;

        public sealed class Sitter { public string Kind; public int Model; public Dictionary<string, int> Look; public string Key; }

        static readonly Dictionary<string, Texture2D> Done = new Dictionary<string, Texture2D>();
        static BountyPortraits _instance;
        Coroutine _work;

        public static Texture2D Of(string key) => key != null && Done.TryGetValue(key, out var t) ? t : null;

        /// <summary>Draws the portraits still missing, then calls back (at once when none is).</summary>
        public static void Draw(List<Sitter> sitters, Action ready)
        {
            sitters.RemoveAll(s => Done.ContainsKey(s.Key));
            if (_instance == null)
            {
                var go = new GameObject("[BountyPortraits]");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<BountyPortraits>();
            }
            if (_instance._work != null) _instance.StopAllCoroutines();
            _instance.DropStage();
            _instance._work = null;
            if (sitters.Count == 0) { ready(); return; }
            _instance._work = _instance.StartCoroutine(_instance.Sit(sitters, ready));
        }

        CodexPreview _stage;
        void DropStage() { if (_stage != null) Destroy(_stage.gameObject); _stage = null; }

        IEnumerator Sit(List<Sitter> sitters, Action ready)
        {
            _stage = CodexPreview.Create(Size, Size); // the preview doubles it
            _stage.GetComponentInChildren<Camera>().backgroundColor = new Color(Glare, Glare, Glare, 1f);
            foreach (var s in sitters)
            {
                if (Done.ContainsKey(s.Key)) continue;
                _stage.Show(s.Kind, s.Model, s.Look, "");
                float until = Time.unscaledTime + Patience;
                yield return null;
                while (_stage.Loading && Time.unscaledTime < until) yield return null;
                if (_stage.Loading || _stage.Failed) { Done[s.Key] = null; continue; }
                // the model is posed and framed a few frames after it is there (CodexPreview.Fit)
                for (int i = 0; i < 8; i++) yield return null;
                yield return new WaitForEndOfFrame();
                try { Done[s.Key] = Ink(_stage.Texture); }
                catch (Exception e) { Done[s.Key] = null; Debug.LogWarning("[OpenVCO.UI] bounty portrait " + s.Key + ": " + e.Message); }
            }
            DropStage();
            _work = null;
            ready();
        }

        static Texture2D Ink(RenderTexture from)
        {
            int w = from.width, h = from.height;
            var was = RenderTexture.active;
            RenderTexture.active = from;
            var read = new Texture2D(w, h, TextureFormat.RGBAFloat, false, true);
            read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = was;
            var px = read.GetPixels();
            Destroy(read);
            float glare = Mathf.Max(0.5f, px[0].grayscale); // 1 where the texture format keeps no more
            var cover = new float[px.Length];
            var tone = new float[px.Length];
            var sorted = new List<float>();
            for (int i = 0; i < px.Length; i++)
            {
                float lum = px[i].grayscale;
                // an edge pixel mixes the model with the glare: undo the mix
                float c = Mathf.Clamp01((glare - lum) / (glare - 0.25f * Mathf.Min(1f, glare)));
                if (lum < 0.9f * glare && lum < 1f) c = Mathf.Max(c, 0.9f);
                cover[i] = c < 0.06f ? 0f : c;
                float own = c > 0.06f ? Mathf.Clamp01((lum - (1f - c) * glare) / c) : 1f;
                tone[i] = Mathf.Pow(own, 1f / 2.2f);
                if (c > 0.95f) sorted.Add(tone[i]);
            }
            if (sorted.Count < 40) return null;
            sorted.Sort();
            float low = sorted[(int)(sorted.Count * 0.04f)], high = Mathf.Max(low + 0.12f, sorted[(int)(sorted.Count * 0.96f)]);
            var ink = new Color32[px.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    float dark = 1f - Mathf.Clamp01((tone[i] - low) / (high - low));
                    // lines where the cover or the tone changes
                    int r = y * w + Mathf.Min(w - 1, x + 1), u = Mathf.Min(h - 1, y + 1) * w + x;
                    float line = Mathf.Abs(cover[i] - cover[r]) + Mathf.Abs(cover[i] - cover[u]);
                    float crease = (Mathf.Abs(tone[i] - tone[r]) + Mathf.Abs(tone[i] - tone[u])) * Mathf.Min(cover[i], Mathf.Min(cover[r], cover[u]));
                    float hatch = (x + y) % 5 < 2 && dark > 0.35f ? 0.16f : 0f;
                    float a = cover[i] * (0.10f + 0.68f * dark * dark + 0.12f * dark + hatch) + Mathf.Clamp01(line * 1.4f) * 0.8f + Mathf.Clamp01(crease * 1.6f) * 0.35f;
                    ink[i] = new Color(0.20f, 0.12f, 0.075f, Mathf.Clamp01(a));
                }
            // cut to the model, square, with a little paper around it
            int x0 = w, x1 = 0, y0 = h, y1 = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (cover[y * w + x] > 0.3f) { x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y); }
            int side = Mathf.RoundToInt(Mathf.Max(x1 - x0, y1 - y0) * 1.14f) + 2, left = (x0 + x1 - side) / 2, foot = (y0 + y1 - side) / 2;
            var cut = new Color32[side * side];
            for (int y = 0; y < side; y++)
                for (int x = 0; x < side; x++)
                    if (left + x >= 0 && left + x < w && foot + y >= 0 && foot + y < h) cut[y * side + x] = ink[(foot + y) * w + left + x];
            ink = cut;
            w = h = side;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "bounty portrait", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            t.SetPixels32(ink);
            t.Apply(true, true);
            return t;
        }
    }
}
