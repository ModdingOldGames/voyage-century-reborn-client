// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine),
// src/libs/ball_splash/src/t_splash.cpp (TSplash::Start / HeightF / Process / Process2), ball_splash_defines.h, GPL-3.0
using System.Collections.Generic;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// BallSplash.dll (Storm TSplash) for cannonballs that hit the water: up to 100 splashes, each an 8 x 8 grid of 4.1 m
    /// (grown by 1..2) hugging the wave with a ring-shaped bump (HeightF) textured explos.tga, alpha in over 700 ms and out
    /// by 4.7 s; plus 4 vertical planes up to 10 m high crossing at the centre, playing the 64-frame strip. Drawn with the
    /// Splash technique's alpha blend.
    /// VCO 0.70 (BallSplash.dll, VCO's own rewrite: particles.ini [ball_splash]): the strip is ball_splash.tga (2048 x 128,
    /// 64 frames of 32 x 128 with real alpha), particles_frame_num 64 over lifetime 2000 ms (31 ms a frame), key_alpha 1;
    /// Storm's splash.tga is a single 128 x 128 spray blob in VCO, and sampling a 1/64 column of it stretched over the
    /// planes drew the streaked rectangular column of audit 2026-12-12. The planes keep the frame's 1:4 shape.
    /// </summary>
    public sealed class BallSplash : MonoBehaviour
    {
        const int MaxSplashes = 100, Grid = 8, Planes = 4, Frames = 64, FadeIn = 700, FadeTime = 4700;
        const float FrameDelay = 2000f / 64f; // [ball_splash] lifetime 2000 ms / particles_frame_num 64
        const float GridLength = 4.1f, PlaneHeight = 10f, PlaneWidth = PlaneHeight / 4f, MoveY = -0.05f, MoveY2 = -0.5f;

        sealed class Splash { public Vector3 Centre; public float Time, Grow, Height, Width2; }
        readonly List<Splash> _splashes = new List<Splash>();
        Mesh _grid, _planes;
        Material _gridMat, _planeMat;
        static BallSplash _instance;

        static float Upper(float x) => x * (0.5f + 0.5f * Random.value);

        /// <summary>A splash at a point on the water.</summary>
        public static void Add(Vector3 at)
        {
            if (!DisplayOptions.AllowParticle()) return;
            if (_instance == null) _instance = new GameObject("[OpenVCO BallSplash]").AddComponent<BallSplash>();
            var list = _instance._splashes;
            if (list.Count >= MaxSplashes) list.RemoveAt(0);
            list.Add(new Splash { Centre = at, Grow = Upper(2f), Height = Upper(PlaneHeight) });
            var last = list[list.Count - 1];
            last.Width2 = last.Height / PlaneHeight * PlaneWidth / 2f; // the frame's 1:4 shape
        }

        void Awake()
        {
            var gd = new ParticleFx.Def { Name = "ballsplash grid", Texture = "explos.tga", Technique = "particles" };
            var pd = new ParticleFx.Def { Name = "ballsplash planes", Texture = "ball_splash.tga", Technique = "particles" };
            _gridMat = ParticleFx.MaterialFor(gd);
            _planeMat = ParticleFx.MaterialFor(pd);
            // 64 frames side by side: no bleeding of the neighbour frame at the edges
            var strip = _planeMat != null ? _planeMat.GetTexture("_BaseMap") : null;
            if (strip != null) strip.wrapMode = TextureWrapMode.Clamp;
            _grid = new Mesh { name = "ball splash grid" }; _grid.MarkDynamic();
            _planes = new Mesh { name = "ball splash planes" }; _planes.MarkDynamic();
        }

        static float HeightF(float time, float r)
        {
            float rK = (GridLength - r) / GridLength;
            float k = 1f - Mathf.Min(1f, time / FadeTime);
            return (0.55f + k * Mathf.Abs(Mathf.Cos(rK * 10f + time / 700f))) * rK * rK;
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f) * 1000f;
            for (int i = _splashes.Count - 1; i >= 0; i--)
            {
                _splashes[i].Time += dt;
                if (_splashes[i].Time > FadeTime) _splashes.RemoveAt(i);
            }
            if (_splashes.Count == 0) return;
            var gv = new List<Vector3>(); var gc = new List<Color>(); var guv = new List<Vector2>(); var gt = new List<int>();
            var pv = new List<Vector3>(); var pc = new List<Color>(); var puv = new List<Vector2>(); var pt = new List<int>();
            float step = GridLength / Grid, half = GridLength / 2f, dU = 1f / Frames;
            foreach (var s in _splashes)
            {
                float mid = OceanWaves.Height(s.Centre.x, s.Centre.z) + MoveY;
                float frameEnd = Frames * FrameDelay / 2f;
                float alpha = s.Time < FadeIn ? s.Time / FadeIn : s.Time < frameEnd ? 1f : 1f - (s.Time - frameEnd) / (FadeTime - frameEnd);
                int b = gv.Count;
                for (int z = 0; z < Grid; z++)
                for (int x = 0; x < Grid; x++)
                {
                    float px = s.Centre.x + s.Grow * (step * x - half), pz = s.Centre.z + s.Grow * (step * z - half);
                    float y = mid + 2f * MoveY;
                    if (x > 0 && z > 0 && x < Grid - 1 && z < Grid - 1)
                    {
                        float dx = step * x - half, dz = step * z - half;
                        y = mid + HeightF(s.Time, Mathf.Sqrt(dx * dx + dz * dz));
                    }
                    gv.Add(new Vector3(px, y, pz));
                    gc.Add(new Color(1, 1, 1, Mathf.Clamp01(alpha)));
                    guv.Add(new Vector2(x / (float)(Grid - 1), z / (float)(Grid - 1)));
                }
                for (int z = 0; z < Grid - 1; z++)
                for (int x = 0; x < Grid - 1; x++)
                {
                    int i0 = b + z * Grid + x;
                    gt.Add(i0); gt.Add(i0 + Grid); gt.Add(i0 + 1); gt.Add(i0 + 1); gt.Add(i0 + Grid); gt.Add(i0 + Grid + 1);
                }
                if (s.Time > (Frames - 1) * FrameDelay) continue;
                float u = Mathf.Min(1f - dU, dU * (int)(s.Time / FrameDelay));
                float a = 0f;
                for (int i = 0; i < Planes; i++, a += Mathf.PI / Planes)
                {
                    var off = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * s.Width2;
                    int q = pv.Count;
                    pv.Add(s.Centre - off + Vector3.up * 0f); pv[q] = new Vector3(pv[q].x, mid + s.Height + MoveY2, pv[q].z);
                    pv.Add(new Vector3(s.Centre.x - off.x, mid + MoveY2, s.Centre.z - off.z));
                    pv.Add(new Vector3(s.Centre.x + off.x, mid + MoveY2, s.Centre.z + off.z));
                    pv.Add(new Vector3(s.Centre.x + off.x, mid + s.Height + MoveY2, s.Centre.z + off.z));
                    puv.Add(new Vector2(u, 1)); puv.Add(new Vector2(u, 0)); puv.Add(new Vector2(u + dU, 0)); puv.Add(new Vector2(u + dU, 1));
                    // [ball_splash] key_alpha 1 throughout; the last frames fade so the column does not pop out
                    float fa = Mathf.Clamp01(((Frames - 1) * FrameDelay - s.Time) / (8f * FrameDelay));
                    for (int k = 0; k < 4; k++) pc.Add(new Color(1f, 1f, 1f, fa));
                    pt.Add(q); pt.Add(q + 1); pt.Add(q + 2); pt.Add(q); pt.Add(q + 2); pt.Add(q + 3);
                }
            }
            Draw(_grid, gv, gc, guv, gt, _gridMat);
            Draw(_planes, pv, pc, puv, pt, _planeMat);
        }

        void Draw(Mesh m, List<Vector3> v, List<Color> c, List<Vector2> uv, List<int> t, Material mat)
        {
            m.Clear();
            if (t.Count == 0 || mat == null) return;
            m.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(v); m.SetColors(c); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds();
            Graphics.DrawMesh(m, Matrix4x4.identity, mat, 0, null, 0, null, false, false, false);
        }

        void OnDestroy() { if (_instance == this) _instance = null; Destroy(_grid); Destroy(_planes); }
    }
}
