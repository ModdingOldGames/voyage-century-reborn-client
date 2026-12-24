using System.Collections.Generic;
using OpenVCO.Audio;
using UnityEngine;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// Our own pigeon and gull: about 200 triangles, one painted picture each and a mesh per pose (standing, pecking, gliding, four
    /// of the wing beat), all built here; nothing of 0.70 is in them. Origin at the feet, +Z ahead; in flight at the body's middle.
    /// </summary>
    internal static class BirdMesh
    {
        public const int Stand = 0, Peck = 1, Glide = 2, Beat = 3;
        static readonly Mesh[] Pigeon = new Mesh[7], Gull = new Mesh[7];
        static readonly Material[] Coats = new Material[2];
        static AudioClip _whirr;

        public static Mesh Pose(bool gull, int pose)
        {
            var set = gull ? Gull : Pigeon;
            return set[pose] ? set[pose] : set[pose] = Build(gull, pose);
        }

        sealed class Shape
        {
            public readonly List<Vector3> V = new List<Vector3>(); public readonly List<Vector2> Uv = new List<Vector2>(); public readonly List<int> Ix = new List<int>();
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int i = V.Count;
                V.Add(a); V.Add(b); V.Add(c); V.Add(d); Uv.Add(ua); Uv.Add(ub); Uv.Add(uc); Uv.Add(ud);
                Ix.Add(i); Ix.Add(i + 1); Ix.Add(i + 2); Ix.Add(i); Ix.Add(i + 2); Ix.Add(i + 3);
            }
        }

        // z, y, half width, half height, place along the body picture
        static readonly float[] Standing =
        {
            -.205f, .088f, .024f, .005f, 0f, -.125f, .112f, .031f, .014f, .15f, -.065f, .136f, .05f, .043f, .3f, .005f, .158f, .061f, .06f, .45f,
            .058f, .184f, .05f, .052f, .6f, .087f, .217f, .031f, .032f, .7f, .097f, .246f, .024f, .025f, .78f, .11f, .27f, .023f, .023f, .86f,
            .131f, .271f, .011f, .01f, .93f, .163f, .262f, .001f, .001f, 1f,
        };
        static readonly float[] Pecking =
        {
            -.2f, .15f, .024f, .005f, 0f, -.122f, .152f, .031f, .014f, .15f, -.062f, .152f, .05f, .043f, .3f, .008f, .148f, .061f, .058f, .45f,
            .062f, .137f, .049f, .05f, .6f, .1f, .115f, .031f, .032f, .7f, .122f, .088f, .024f, .025f, .78f, .136f, .063f, .023f, .023f, .86f,
            .146f, .043f, .011f, .01f, .93f, .158f, .012f, .001f, .001f, 1f,
        };
        static readonly float[] Flying =
        {
            -.225f, .004f, .062f, .004f, 0f, -.13f, .004f, .034f, .013f, .15f, -.065f, 0f, .05f, .038f, .3f, .005f, -.004f, .058f, .05f, .45f,
            .06f, .004f, .046f, .044f, .6f, .1f, .013f, .03f, .031f, .7f, .125f, .02f, .024f, .025f, .78f, .15f, .024f, .022f, .022f, .86f,
            .169f, .021f, .01f, .009f, .93f, .2f, .014f, .001f, .001f, 1f,
        };

        static Mesh Build(bool gull, int pose)
        {
            var s = new Shape();
            var body = pose == Stand ? Standing : pose == Peck ? Pecking : Flying;
            float slim = gull ? .86f : 1f;
            Tube(s, body, slim, gull);
            if (pose <= Peck) { Folded(s, body, slim, gull); Legs(s, gull); }
            else
            {
                float inner = pose == Glide ? 9f : pose == Beat ? 48f : pose == Beat + 1 ? 16f : pose == Beat + 2 ? -24f : 6f;
                float outer = pose == Glide ? -5f : pose == Beat ? 58f : pose == Beat + 1 ? 34f : pose == Beat + 2 ? -14f : -26f;
                if (gull && pose > Glide) { inner *= .62f; outer *= .55f; }
                Spread(s, inner, outer, gull ? .43f : .31f, gull ? .062f : .078f);
            }
            var m = new Mesh { name = (gull ? "gull " : "pigeon ") + pose };
            m.SetVertices(s.V); m.SetUVs(0, s.Uv); m.SetTriangles(s.Ix, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            m.UploadMeshData(false);
            return m;
        }

        const int Sides = 9;

        /// <summary>Ellipses strung along the back, square to its line. The body picture: along it in u, from belly to back in v (0 to .5).</summary>
        static void Tube(Shape s, float[] ring, float slim, bool gull)
        {
            int n = ring.Length / 5, first = s.V.Count;
            for (int i = 0; i < n; i++)
            {
                int k = i * 5, a = Mathf.Max(0, i - 1) * 5, b = Mathf.Min(n - 1, i + 1) * 5;
                var along = new Vector3(0f, ring[b + 1] - ring[a + 1], ring[b] - ring[a]).normalized;
                var up = Vector3.Cross(along, Vector3.right);
                float thin = i >= 7 && gull ? 1.15f : 1f;
                for (int j = 0; j <= Sides; j++)
                {
                    float t = j / (float)Sides * Mathf.PI * 2f, c = -Mathf.Cos(t);
                    s.V.Add(new Vector3(0f, ring[k + 1], ring[k]) + Vector3.right * (Mathf.Sin(t) * ring[k + 2] * slim) + up * (c * ring[k + 3] * slim * thin));
                    s.Uv.Add(new Vector2(.01f + ring[k + 4] * .98f, .01f + (c * .5f + .5f) * .47f));
                }
            }
            for (int i = 0; i + 1 < n; i++)
                for (int j = 0; j < Sides; j++)
                {
                    int p = first + i * (Sides + 1) + j, q = p + Sides + 1;
                    s.Ix.Add(p); s.Ix.Add(q); s.Ix.Add(p + 1); s.Ix.Add(p + 1); s.Ix.Add(q); s.Ix.Add(q + 1);
                }
        }

        /// <summary>The closed wings lie on the flanks and cross over the tail. The wing picture: root to tip in u, back to front edge in v (.5 to 1).</summary>
        static void Folded(Shape s, float[] ring, float slim, bool gull)
        {
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 last0 = default, last1 = default; float lastU = 0f;
                for (int i = 0; i < 5; i++)
                {
                    // from the shoulder (ring 4) back past the tail
                    float at = i / 4f;
                    int k = Mathf.Max(0, 4 - i) * 5;
                    float z = ring[k] - (i == 4 && gull ? .035f : 0f), y = ring[k + 1], w = ring[k + 2] * slim, h = ring[k + 3] * slim;
                    var top = new Vector3(side * Mathf.Max(.006f, w * .72f + .004f), y + h * .78f + .004f, z);
                    var low = new Vector3(side * Mathf.Max(.012f, w * 1.06f + .004f), y - h * (i == 0 ? .05f : .28f) - (i >= 3 ? .006f : 0f), z);
                    if (i > 0)
                        s.Quad(last0, top, low, last1, new Vector2(lastU, .98f), new Vector2(at * .98f + .01f, .98f), new Vector2(at * .98f + .01f, .52f), new Vector2(lastU, .52f));
                    last0 = top; last1 = low; lastU = at * .98f + .01f;
                }
            }
        }

        static void Spread(Shape s, float inner, float outer, float half, float chord)
        {
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 Point(float reach, float z)
                {
                    float a = Mathf.Min(reach, .45f) * half, b = Mathf.Max(0f, reach - .45f) * half;
                    float x = .03f + Mathf.Cos(inner * Mathf.Deg2Rad) * a + Mathf.Cos(outer * Mathf.Deg2Rad) * b;
                    float y = .022f + Mathf.Sin(inner * Mathf.Deg2Rad) * a + Mathf.Sin(outer * Mathf.Deg2Rad) * b;
                    return new Vector3(side * x, y, z);
                }
                float[] reaches = { 0f, .25f, .45f, .72f, 1f };
                float[] front = { .055f, .078f, .085f, .05f, -.03f }, depth = { 1.75f, 1.8f, 1.65f, 1.3f, .25f };
                for (int i = 0; i + 1 < reaches.Length; i++)
                {
                    float u0 = .01f + reaches[i] * .98f, u1 = .01f + reaches[i + 1] * .98f;
                    s.Quad(Point(reaches[i], front[i]), Point(reaches[i + 1], front[i + 1]), Point(reaches[i + 1], front[i + 1] - chord * depth[i + 1]), Point(reaches[i], front[i] - chord * depth[i]),
                        new Vector2(u0, .98f), new Vector2(u1, .98f), new Vector2(u1, .52f), new Vector2(u0, .52f));
                }
            }
        }

        static void Legs(Shape s, bool gull)
        {
            // the beak's end of the body picture has the colour of the legs
            var c = new Vector2(.985f, .03f);
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * .02f, w = .0045f;
                var hip = new Vector3(x, .115f, .0f); var foot = new Vector3(x, .004f, .012f);
                s.Quad(hip + Vector3.right * w, hip - Vector3.right * w, foot - Vector3.right * w, foot + Vector3.right * w, c, c, c, c);
                s.Quad(hip + Vector3.forward * w, hip - Vector3.forward * w, foot - Vector3.forward * w, foot + Vector3.forward * w, c, c, c, c);
                float toe = gull ? .017f : .012f;
                s.Quad(foot + new Vector3(-toe, 0f, .03f), foot + new Vector3(toe, 0f, .03f), foot + new Vector3(.003f, 0f, -.014f), foot + new Vector3(-.003f, 0f, -.014f), c, c, c, c);
            }
        }

        // ---- the coat ----------------------------------------------------------------------------------------------------------------

        public static Material Material(bool gull)
        {
            int k = gull ? 1 : 0;
            if (Coats[k]) return Coats[k];
            const int n = 128;
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + .5f) / n, v = (y + .5f) / n;
                    var c = v < .5f ? Body(gull, u, v * 2f) : WingAt(gull, u, v * 2f - 1f);
                    float barbs = 1f + .05f * Mathf.Sin(u * 210f + Mathf.Sin(v * 70f) * 1.7f) + .04f * (Mathf.PerlinNoise(u * 26f, v * 26f) - .5f) * 2f;
                    px[y * n + x] = new Color(Mathf.Clamp01(c.r * barbs), Mathf.Clamp01(c.g * barbs), Mathf.Clamp01(c.b * barbs), 1f);
                }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = gull ? "gull coat" : "pigeon coat", wrapMode = TextureWrapMode.Clamp, anisoLevel = 2 };
            tex.SetPixels(px); tex.Apply(true, true);
            var m = new Material(Shader.Find("OpenVCO/SceneUnlit")) { name = tex.name, enableInstancing = true };
            m.SetTexture("_BaseMap", tex);
            m.SetFloat("_UseVertexColor", 0f); m.SetFloat("_ColorScale", .95f); m.SetFloat("_Cutoff", 0f);
            return Coats[k] = m;
        }

        static Color Rgb(int hex) => new Color((hex >> 16) / 255f, (hex >> 8 & 255) / 255f, (hex & 255) / 255f);

        /// <summary>u from the tail (0) to the tip of the beak (1), v from the belly (0) over the flank to the back (1).</summary>
        static Color Body(bool gull, float u, float v)
        {
            float shade = Mathf.Lerp(.74f, 1.04f, Mathf.SmoothStep(0f, 1f, v));
            if (gull)
            {
                if (u > .905f) return u > .955f && v < .55f && u < .975f ? Rgb(0xB5442E) : Rgb(0xD9A83A);
                if (u > .845f && u < .868f && v > .52f && v < .7f) return Rgb(0x1C1B1A);
                var back = u > .2f && u < .6f && v > .62f ? Rgb(0xA3ABB3) : Rgb(0xECEBE6);
                return back * shade;
            }
            if (u > .9f) return u < .925f ? Rgb(0xD8D4CE) : u > .975f ? Rgb(0x9A5448) : Rgb(0x4A4745);
            if (u > .845f && u < .865f && v > .52f && v < .7f) return Rgb(0xC2571F);
            var c = Rgb(0x7F8896);
            if (u < .05f) c = Rgb(0x33363D);
            else if (u < .24f) c = Color.Lerp(Rgb(0x6A7280), Rgb(0x939BA8), v);
            else if (u > .8f) c = Rgb(0x59626F);
            else if (u > .56f)
            {
                // the neck shimmers green and violet
                float t = Mathf.Sin((u - .56f) * 38f + v * 5f) * .5f + .5f;
                c = Color.Lerp(Rgb(0x4F6D5F), Rgb(0x6B5670), t);
                c = Color.Lerp(Rgb(0x7F8896), c, Mathf.InverseLerp(.56f, .64f, u));
            }
            return c * shade;
        }

        /// <summary>u from the shoulder to the tip, v from the trailing (0) to the leading edge (1).</summary>
        static Color WingAt(bool gull, float u, float v)
        {
            float feather = 1f - .1f * Mathf.Pow(Mathf.Abs(Mathf.Sin(u * 34f)), 6f) * (1f - v);
            if (gull)
            {
                var c = Color.Lerp(Rgb(0xA9B1B9), Rgb(0x9AA3AC), u);
                if (v < .12f) c = Rgb(0xEDECE8);
                if (u > .84f) c = u > .95f && v > .4f ? Rgb(0xE8E6E0) : Rgb(0x25272A);
                return c * feather;
            }
            var g = Color.Lerp(Rgb(0xA3ABB7), Rgb(0x868E9B), u);
            if (u < .62f && (v > .1f && v < .2f || v > .32f && v < .42f)) g = Rgb(0x2F3238); // the two bars
            if (u > .72f) g = Color.Lerp(g, Rgb(0x464B54), Mathf.InverseLerp(.72f, .92f, u));
            return g * feather;
        }

        // ---- the clatter of wings ------------------------------------------------------------------------------------------------------

        /// <summary>A flock going up: quick soft claps of noise made here (0.70 has no sound for it).</summary>
        public static void Whirr(Vector3 at)
        {
            float volume = VcoAudio.SfxVolume * .4f;
            if (volume < .01f) return;
            if (!_whirr)
            {
                const int rate = 22050;
                var data = new float[(int)(rate * 1.5f)];
                var dice = new System.Random(5);
                float low = 0f, band = 0f;
                for (int bird = 0; bird < 6; bird++)
                {
                    float start = (float)dice.NextDouble() * .35f, beat = 8f + (float)dice.NextDouble() * 2.5f, loud = .5f + (float)dice.NextDouble() * .5f;
                    for (int i = 0; i < data.Length; i++)
                    {
                        float t = i / (float)rate - start;
                        if (t < 0f) continue;
                        float phase = Mathf.Repeat(t * beat, 1f);
                        float clap = Mathf.Exp(-phase * 11f) * (1f - Mathf.Exp(-phase * 90f));
                        float noise = (float)dice.NextDouble() * 2f - 1f;
                        low += (noise - low) * .28f; band += (low - band) * .05f;
                        data[i] += (low - band) * clap * loud * Mathf.Exp(-t * 2.3f) * .5f;
                    }
                }
                float peak = .01f;
                foreach (float s in data) peak = Mathf.Max(peak, Mathf.Abs(s));
                for (int i = 0; i < data.Length; i++) data[i] *= .7f / peak * Mathf.Min(1f, (data.Length - i) / 2200f);
                _whirr = AudioClip.Create("wings", data.Length, 1, rate, false);
                _whirr.SetData(data, 0);
            }
            AudioSource.PlayClipAtPoint(_whirr, at, volume);
        }
    }
}
