// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine),
// src/libs/sea_foam/src/seafoam_ps.cpp (SEAFOAM_PS::Init/EmitParticle/ProcessParticles/SetParticlesTracks/
// UpdateVertexBuffer), src/libs/sink_effect/src/seps.cpp, GPL-3.0
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// One running particles.ini system with Storm's ini particle integration (see ParticleFx). Particles live in world
    /// space; the emitter follows this transform (Storm's LinkToObject) and emits along its up axis. Quads face the camera
    /// as Storm builds them in view space, rotated by the particle angle (flashtail systems: stretched along the motion
    /// instead), and are drawn in slot order with the Particles.sha blend of the system's technique.
    /// </summary>
    public sealed class StormParticles : MonoBehaviour
    {
        struct P
        {
            public Vector3 Pos, Prev, Ang, V, Chaos;
            public float Size, PrevSize, Weight, Spin, SpinVal, Angle, Speed, SpeedChaos, SpeedVal, Time;
            public Color32 Color;
            public bool Live, Done;
            public int Steps; // updates since emission (Particles.dll draws a flashtail from the second one)
            public byte Frame; // random byte picking the texture_frame cell
        }

        ParticleFx.Def _d;
        P[] _p;
        float _scale = 1f, _sinceEmit, _emitRand, _systemLife;
        bool _repeat, _complete;
        int _frames;
        float _age;
        Mesh _mesh;
        Material _mat;
        Vector3[] _verts;
        Color32[] _cols;
        Vector2[] _uvs;

        /// <summary>Number of live particles (diagnostics).</summary>
        public int LiveCount { get; private set; }
        public bool Complete => _complete;

        static readonly int WindId = Shader.PropertyToID("_VcoWindDir");
        static float R() => Random.value; // rand()/RAND_MAX
        static float Half() => 0.5f - Random.value;

        public void Init(ParticleFx.Def d, float scale, float systemLifeMs)
        {
            _d = d;
            _scale = Mathf.Max(0.001f, scale);
            _repeat = d.Repeat;
            _systemLife = systemLifeMs;
            _sinceEmit = d.EmissionTime;
            _emitRand = d.EmissionTimeRand * R();
            _p = new P[d.Count];
            Vector3 emitter = transform.position, dir = transform.up;
            for (int n = 0; n < _p.Length; n++)
            {
                ref P p = ref _p[n];
                p.Pos = emitter + _scale * d.EmitRadius * new Vector3(Half(), Half(), Half());
                p.Color = d.Color;
                p.Weight = d.Weight + d.WeightDeviation * Half();
                p.SpeedVal = d.Speed + d.SpeedDeviation * Half();
                p.Ang = Direction(dir);
                p.Chaos = 0.0001f * new Vector3(Half(), Half(), Half());
                p.SpeedChaos = 1f - 0.1f * R();
                p.SpinVal = d.Spin + d.SpinDeviation * Half();
                p.Spin = p.SpinVal;
                p.Frame = (byte)Random.Range(0, 256);
            }
            _mat = ParticleFx.MaterialFor(d);
            _mesh = new Mesh { name = "fx " + d.Name };
            _mesh.MarkDynamic();
            _verts = new Vector3[_p.Length * 4];
            _cols = new Color32[_p.Length * 4];
            _uvs = new Vector2[_p.Length * 4];
            var tris = new int[_p.Length * 6];
            for (int n = 0; n < _p.Length; n++)
            {
                int v = n * 4, t = n * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
                // texture_frame N: an N x N atlas, the cell picked by the particle's random byte (Particles.dll: u cell
                // (r & (N-1)) / N, v cell ((r / N) & (N-1)) / N, D3D v from the top). Particles.dll divides u by N x
                // particles_frame_num (default 1; its strip animation adds (time % frames) / frames), so wy0029, a strip
                // of 8 pictures declared as texture_frame 8, shows 1/8 x 1/8 slices of the strip there too
                int nf = Mathf.Max(1, d.TextureFrame), r = _p[n].Frame;
                float cw = 1f / nf, u0 = (r & (nf - 1)) * cw, vTop = 1f - ((r / nf) & (nf - 1)) * cw, vBot = vTop - cw;
                _uvs[v] = new Vector2(u0, vTop); _uvs[v + 1] = new Vector2(u0, vBot); _uvs[v + 2] = new Vector2(u0 + cw, vBot); _uvs[v + 3] = new Vector2(u0 + cw, vTop);
            }
            _mesh.vertices = _verts;
            _mesh.colors32 = _cols;
            _mesh.uv = _uvs;
            _mesh.triangles = tris;
        }

        Vector3 Direction(Vector3 emitDir)
        {
            Vector3 a = _d.RandomDirection
                ? new Vector3(Half(), Half(), Half())
                : emitDir + _d.DirectionDeviation * new Vector3(Half(), Half(), Half());
            return a.sqrMagnitude > 1e-12f ? a.normalized : Vector3.up;
        }

        bool Emit()
        {
            for (int n = 0; n < _p.Length; n++)
            {
                ref P p = ref _p[n];
                if (p.Live) continue;
                if (p.Done && !_repeat) continue;
                p.Time = 0;
                p.Pos = transform.position + _scale * _d.EmitRadius * new Vector3(Half(), Half() * _d.EmitHeight, Half());
                p.Speed = 0;
                p.Ang = Direction(transform.up);
                p.V = p.Ang * p.Speed;
                p.Prev = p.Pos;
                p.Steps = 0;
                p.Live = true;
                return true;
            }
            return false;
        }

        void Process(float dt)
        {
            if (_systemLife > 0)
            {
                _systemLife -= dt;
                if (_systemLife <= 0) _repeat = false;
            }
            float sink = _d.Gravity * _scale;
            for (int n = 0; n < _p.Length; n++)
            {
                ref P p = ref _p[n];
                if (!p.Live) continue;
                p.Time += dt;
                if (p.Time > _d.Lifetime)
                {
                    p.Live = false;
                    if (!_repeat) p.Done = true;
                    p.Size = 0;
                    p.Color = _d.Color;
                    p.Time = 0;
                    continue;
                }
                p.Prev = p.Pos;
                p.Pos += dt * (p.V + p.Chaos);
                p.Steps++;
                p.Angle += dt * p.Spin;
                p.Pos.y -= p.Weight * sink * dt;
                p.Speed *= p.SpeedChaos;
                p.V = p.Ang * p.Speed;
            }
            // one_emit_particles_num particles per emission interval (Particles.dll; Storm: one; a zero interval = one
            // emission per 60 Hz frame here)
            _sinceEmit += dt;
            float interval = Mathf.Max(1000f / 60f, _d.EmissionTime + _emitRand);
            int guard = 0;
            while (_sinceEmit >= interval && guard++ < 8)
            {
                int emitted = 0;
                while (emitted < _d.OneEmit && Emit()) emitted++;
                if (emitted > 0) _sinceEmit -= interval; else { _sinceEmit = 0; break; }
                _emitRand = _d.EmissionTimeRand * R();
                interval = Mathf.Max(1000f / 60f, _d.EmissionTime + _emitRand);
            }
            if (!_repeat)
            {
                _frames++;
                if (_frames > _p.Length)
                {
                    _complete = true;
                    for (int n = 0; n < _p.Length; n++) if (!_p[n].Done) { _complete = false; break; }
                }
            }
        }

        void Tracks(float dt)
        {
            Vector4 g = Shader.GetGlobalVector(WindId); // the ocean's wind (cos, sin) when set
            if (g.x != 0 || g.y != 0) ParticleFx.WindDirection = new Vector3(g.x, 0, g.y).normalized;
            Vector3 wind = ParticleFx.WindDirection * ParticleFx.WindPower;
            for (int n = 0; n < _p.Length; n++)
            {
                ref P p = ref _p[n];
                if (!p.Live) continue;
                float t = p.Time;
                p.Color.a = (byte)Mathf.Clamp(255f * ParticleFx.Value(_d.Alpha, t), 0, 255);
                p.PrevSize = p.Size;
                p.Size = ParticleFx.Value(_d.Size, t) * _scale;
                p.Speed = p.SpeedVal * ParticleFx.Value(_d.PSpeed, t) * _scale;
                p.Spin = p.SpinVal * ParticleFx.Value(_d.PSpin, t);
                if (_d.TrackAngle) p.Angle = ParticleFx.Value(_d.Angle, t);
                if (_d.WindEffect != 0 && ParticleFx.WindPower != 0)
                    p.Pos += dt * ParticleFx.Value(_d.Wind, t) * _d.WindEffect * _scale * wind;
            }
        }

        void LateUpdate()
        {
            if (_p == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f) * 1000f;
            Process(dt);
            Tracks(dt);
            _age += dt;
            if (_complete || _age > 120000f) { Destroy(gameObject); return; }
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 right = cam.transform.right, up = cam.transform.up;
            bool tail = _d.FlashTail;
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), max = -min;
            int live = 0;
            for (int n = 0; n < _p.Length; n++)
            {
                ref P p = ref _p[n];
                int v = n * 4;
                if (!p.Live || p.Size <= 0 || p.Color.a == 0)
                {
                    _verts[v] = _verts[v + 1] = _verts[v + 2] = _verts[v + 3] = p.Pos;
                    _cols[v].a = _cols[v + 1].a = _cols[v + 2].a = _cols[v + 3].a = 0;
                    continue;
                }
                if (tail)
                {
                    // flashtail (Particles.dll tail strip): a quad from the previous position along the motion, half
                    // widths prevSize/2 there and size/2 at the head, across the motion in the view plane; fixuptailsize
                    // makes its length prevSize/2 + size/2 instead of the last step; no spin
                    Vector3 step = p.Pos - p.Prev;
                    if (p.Steps < 2 || step.sqrMagnitude < 1e-14f)
                    {
                        _verts[v] = _verts[v + 1] = _verts[v + 2] = _verts[v + 3] = p.Pos;
                        _cols[v].a = _cols[v + 1].a = _cols[v + 2].a = _cols[v + 3].a = 0;
                        continue;
                    }
                    live++;
                    Vector3 dir = step.normalized;
                    float s1 = p.PrevSize * 0.5f, s2 = p.Size * 0.5f;
                    Vector3 a = p.Prev, b = _d.FixupTailSize ? a + dir * (s1 + s2) : p.Pos;
                    Vector3 perp = -Vector3.Dot(dir, up) * right + Vector3.Dot(dir, right) * up;
                    _verts[v] = b - perp * s2;
                    _verts[v + 1] = a - perp * s1;
                    _verts[v + 2] = a + perp * s1;
                    _verts[v + 3] = b + perp * s2;
                    _cols[v] = _cols[v + 1] = _cols[v + 2] = _cols[v + 3] = p.Color;
                    float e = Mathf.Max(s1, s2);
                    min = Vector3.Min(min, Vector3.Min(a, b) - Vector3.one * e);
                    max = Vector3.Max(max, Vector3.Max(a, b) + Vector3.one * e);
                    continue;
                }
                live++;
                float h = p.Size * 0.5f, c = Mathf.Cos(p.Angle), s = Mathf.Sin(p.Angle);
                // view-space corners (-h,h) (-h,-h) (h,-h) (h,h) rotated about the view axis
                Vector3 ax = (c * right + s * up) * h, ay = (-s * right + c * up) * h;
                _verts[v] = p.Pos - ax + ay;
                _verts[v + 1] = p.Pos - ax - ay;
                _verts[v + 2] = p.Pos + ax - ay;
                _verts[v + 3] = p.Pos + ax + ay;
                _cols[v] = _cols[v + 1] = _cols[v + 2] = _cols[v + 3] = p.Color;
                min = Vector3.Min(min, p.Pos - Vector3.one * h);
                max = Vector3.Max(max, p.Pos + Vector3.one * h);
            }
            LiveCount = live;
            if (live == 0) return;
            _mesh.vertices = _verts;
            _mesh.colors32 = _cols;
            _mesh.bounds = new Bounds((min + max) * 0.5f, max - min);
            Graphics.DrawMesh(_mesh, Matrix4x4.identity, _mat, gameObject.layer, null, 0, null, false, false, false);
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
