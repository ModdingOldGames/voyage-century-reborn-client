// Portions ported from Storm Engine (https://github.com/storm-devs/storm-engine), src/libs/ship/src/ship.cpp
// (SHIP::ShipRocking), GPL-3.0
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Rides an assembled ship on the waves: heave from the wave height at the hull, pitch and roll from bow/stern and
    /// port/starboard samples, heel into turns, a foam wake (TrailRenderer, particles/seafoam) and bow spray while under way,
    /// and the sinking sequence (list, settle by the stern, go under) when the entity is Dead.
    /// </summary>
    public sealed class ShipView : MonoBehaviour
    {
        public ShipModel Model;
        Transform _motion;
        TrailRenderer _wake;
        float _heave, _pitch, _roll, _heel, _lastYaw;
        float _sinkTime = -1f;
        float _foamAlpha, _foamScroll;
        /// <summary>Splash fit against the 0.70 sailing captures (AgentBridge "splash band spray").</summary>
        public static float FoamMax = 0.3f;
        MaterialPropertyBlock _foamBlock;
        Vector3 _lastPos;
        public float Speed { get; private set; }
        /// <summary>Speed that drives the enhanced water's analytic bow wave and Kelvin wake: follows the speed up at once and
        /// decays over several seconds after a stop, so the wake lingers and dissipates.</summary>
        public float WakeSpeed { get; private set; }
        /// <summary>Every ship on screen (ShipWakes picks the nearest moving ones each frame).</summary>
        public static readonly System.Collections.Generic.List<ShipView> All = new System.Collections.Generic.List<ShipView>();
        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);
        public Transform Motion => _motion;
        public bool Sinking => _sinkTime >= 0;

        static Material _wakeMaterial;

        public static ShipView Attach(Transform entityRoot, GameObject ship)
        {
            var motion = new GameObject("motion").transform;
            motion.SetParent(entityRoot, false);
            ship.transform.SetParent(motion, false);
            var view = entityRoot.gameObject.AddComponent<ShipView>();
            view._motion = motion;
            view.Model = ship.GetComponent<ShipModel>();
            view.BuildWake(entityRoot);
            view.BuildSpray();
            view._lastPos = entityRoot.position;
            view._lastYaw = entityRoot.eulerAngles.y;
            ShipStrategyFx.Attach(entityRoot.gameObject);
            return view;
        }

        ParticleSystem[] _spray;
        static Material _sprayMat;
        /// <summary>Spray droplets per second at full speed (both sides together) [fit: 95-v070-final/21-sail-*].</summary>
        public static float SprayRate = 36f;

        /// <summary>
        /// Bow spray as the 0.70 sailing captures show it: small, short-lived droplet sheets thrown up and outward at the stem
        /// that fall back within a metre or two of the hull (client texture particles/water1, soft speckles, blue-white, alpha
        /// fading over 0.3-0.6 s, stretched along their velocity; particles/Sparcle2 spray mist); emission follows the speed and stops at rest. The foam on
        /// the water along the waterline is the seafoam band (ShipFactory.BuildSeafoam).
        /// </summary>
        void BuildSpray()
        {
            if (Model == null) return;
            if (_sprayMat == null)
            {
                string p = VcoAssets.Instance.Locator.FindTexture("Sparcle2.tga", new[] { "particles" }) ?? VcoAssets.Instance.Locator.FindTexture("water1.tga", new[] { "particles" });
                _sprayMat = new Material(Shader.Find("OpenVCO/Particle")) { name = "bow spray" };
                if (p != null) _sprayMat.SetTexture("_BaseMap", VcoAssets.Instance.Texture(p));
                _sprayMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _sprayMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _sprayMat.SetFloat("_LumAlpha", 1f);
                _sprayMat.renderQueue = 3060;
            }
            _spray = new ParticleSystem[2];
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                var go = new GameObject(side < 0 ? "spray port" : "spray starboard");
                go.transform.SetParent(_motion, false);
                // at the waterline beside the stem (ship space: +Z bow, y 0 = waterline), outside the planking
                // outside the planking: half the hull width plus a margin, low at the waterline
                go.transform.localPosition = new Vector3(side * (Model.Beam * 0.5f + 0.45f), 0.08f, Model.Bounds.max.z - Model.Length * 0.16f);
                // our own hulls: the bounding box ends at the bowsprit, so the stem and the width come from the waterline
                if (Model.Ours)
                {
                    float z = Model.WaterStem - Model.WaterLength * 0.1f;
                    go.transform.localPosition = new Vector3(side * (Model.HalfBeamAt(z) + 0.3f), 0.08f, z);
                }
                // thrown outward and up, a little aft
                // thrown outward, barely up: with the gravity below the apex stays ~0.1 m above the water, far under the deck
                go.transform.localRotation = Quaternion.Euler(-22f, side * 82f, 0f);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = true;
                main.duration = 1f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = new Color(0.86f, 0.93f, 1f, 0.7f);
                main.gravityModifier = 2.0f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 60;
                main.playOnAwake = true;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 15f;
                shape.radius = 0.25f;
                var em = ps.emission;
                em.rateOverTime = 0f;
                var drag = ps.limitVelocityOverLifetime;
                drag.enabled = true;
                drag.drag = 1.2f;
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.3f));
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.5f, 0.55f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = _sprayMat;
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.12f;
                r.lengthScale = 1.3f;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                // the stretched quads stay flat-ish (no tall streaks reaching the gunwale)
                r.maxParticleSize = 0.05f;
                ps.Play();
                _spray[i] = ps;
            }
        }

        static ParticleSystem.Particle[] _sprayBuf;

        /// <summary>Removes spray particles that drift into the hull's box (ship space, half beam / deck height from the hull
        /// bounds) or rise to the deck: no droplets drawn through the planking or over the deck.</summary>
        void CullSprayInHull()
        {
            if (Model == null) return;
            var b = Model.Bounds;
            float deck = Mathf.Max(0.4f, b.max.y * 0.6f);
            _sprayBuf ??= new ParticleSystem.Particle[64];
            foreach (var ps in _spray)
            {
                int n = ps.GetParticles(_sprayBuf);
                bool changed = false;
                for (int i = 0; i < n; i++)
                {
                    var local = _motion.InverseTransformPoint(_sprayBuf[i].position);
                    bool inside = Mathf.Abs(local.x) < b.extents.x && local.z > b.min.z && local.z < b.max.z && local.y < b.max.y;
                    if (Model.Ours) inside = Mathf.Abs(local.x) < Model.HalfBeamAt(local.z) && local.y < b.max.y;
                    if (inside || local.y > deck) { _sprayBuf[i].remainingLifetime = 0f; changed = true; }
                }
                if (changed) ps.SetParticles(_sprayBuf, n);
            }
        }

        void BuildWake(Transform root)
        {
            if (_wakeMaterial == null)
            {
                string p = VcoAssets.Instance.Locator.FindTexture("seafoam.tga", new[] { "particles" });
                _wakeMaterial = new Material(Shader.Find("OpenVCO/Particle")) { name = "wake" };
                if (p != null) _wakeMaterial.SetTexture("_BaseMap", VcoAssets.Instance.Texture(p));
            }
            var go = new GameObject("wake");
            go.transform.SetParent(root, false);
            float stern = Model != null ? Model.Bounds.min.z : -4f;
            go.transform.localPosition = new Vector3(0, 0.08f, stern * 0.8f);
            go.transform.localRotation = Quaternion.Euler(90, 0, 0);
            _wake = go.AddComponent<TrailRenderer>();
            _wake.sharedMaterial = _wakeMaterial;
            _wake.alignment = LineAlignment.TransformZ;
            _wake.time = 7f;
            _wake.minVertexDistance = 1.5f;
            float beam = Model != null ? Model.Beam : 4f;
            _wake.widthCurve = new AnimationCurve(new Keyframe(0, beam * 0.7f), new Keyframe(1, beam * 2.6f));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0.85f, 0), new GradientAlphaKey(0.35f, 0.4f), new GradientAlphaKey(0f, 1) });
            _wake.colorGradient = g;
            _wake.textureMode = LineTextureMode.Stretch;
            _wake.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _wake.receiveShadows = false;
            _wake.emitting = false;
        }

        public void StartSinking()
        {
            if (_sinkTime >= 0) return;
            _sinkTime = 0;
            if (_wake) _wake.emitting = false;
            // 0.70 sinking (capture 93-v070-partB/63-sinking-0/1): no smoke; round white foam patches spread on the water
            // round the hull (Sea.dll SINKEFFECT; drawn here as soft discs) while the ship still floats upright, then the
            // respawn fades the screen out after ~4 s
            ParticleFx.Spawn("sink", transform.position, Quaternion.identity, 1f);
            float beam = Model != null ? Model.Beam : 4f, length = Model != null ? Model.Length : 10f;
            SinkFoam.Spawn(transform.position, Mathf.Max(beam, length * 0.5f) + 1.5f, 6);
            Flotsam.Scatter(transform.position, 5f, 6);
        }

        SailFlutter[] _cloth;
        /// <summary>How far her sails are taken in (<see cref="SailRoll"/>): 0 set, 1 furled. A ship nobody tells keeps them set.</summary>
        public float Furl
        {
            set
            {
                _cloth ??= Model != null ? Model.GetComponentsInChildren<SailFlutter>(true) : System.Array.Empty<SailFlutter>();
                foreach (var c in _cloth) if (c != null) c.Furl = value;
            }
        }

        /// <summary>Heel set by the ship's motion (EntityView / ShipMotion, the original's TURN heel); null = from the yaw rate.</summary>
        public float? HeelDegrees;

        /// <summary>Storm Ship.Rocking y / az (default 1: the hull follows the samples almost at once).</summary>
        public static float RockingFactor = 1f;

        /// <summary>
        /// Storm SHIP::ShipRocking (VCO GameProj SHIP::ShipRocking): the wave height on a 6 x 6 grid over the hull box
        /// (x and z from -0.5 to +0.5 of the box in steps of 0.2); heave = mean of the 36 samples; pitch = mean over the three
        /// row pairs (stern row i vs bow row 5 - i) of atan(height difference / 2 / their half distance); roll the same over
        /// the column pairs, negated. Short waves average out without clamps.
        /// </summary>
        void Rocking(Vector3 pos, out float heave, out float pitch, out float roll)
        {
            Vector3 size = Model != null ? Model.Bounds.size : new Vector3(4f, 3f, 10f);
            float bx = Mathf.Max(1f, size.x), bz = Mathf.Max(2f, size.z);
            var fwd = transform.forward; var right = transform.right;
            var h = _rock ??= new float[6, 6];
            float sum = 0f;
            for (int ix = 0; ix < 6; ix++)
            {
                float x = ix * bx * 0.2f - 0.5f * bx;
                for (int iz = 0; iz < 6; iz++)
                {
                    float z = iz * bz * 0.2f - 0.5f * bz;
                    float px = pos.x + right.x * x + fwd.x * z, pz = pos.z + right.z * x + fwd.z * z;
                    h[ix, iz] = OceanWaves.Height(px, pz);
                    sum += h[ix, iz];
                }
            }
            heave = sum / 36f;
            float ang = 0f;
            for (int iz = 0; iz < 3; iz++)
            {
                float a = 0f, b = 0f;
                for (int ix = 0; ix < 6; ix++) { a += h[ix, iz]; b += h[ix, 5 - iz]; }
                a /= 6f; b /= 6f;
                ang += Mathf.Atan((a - b) / 2f / (0.5f * bz - iz * bz * 0.2f));
            }
            pitch = ang / 3f * Mathf.Rad2Deg;
            ang = 0f;
            for (int ix = 0; ix < 3; ix++)
            {
                float a = 0f, b = 0f;
                for (int iz = 0; iz < 6; iz++) { a += h[ix, iz]; b += h[5 - ix, iz]; }
                a /= 6f; b /= 6f;
                ang += Mathf.Atan((a - b) / 2f / (0.5f * bx - ix * bx * 0.2f));
            }
            roll = -ang / 3f * Mathf.Rad2Deg;
        }

        float[,] _rock;

        void LateUpdate()
        {
            if (_motion == null) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var pos = transform.position;
            var flat = new Vector3(pos.x - _lastPos.x, 0, pos.z - _lastPos.z);
            Speed = Mathf.Lerp(Speed, flat.magnitude / dt, 1 - Mathf.Exp(-dt * 3));
            _lastPos = pos;
            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(_lastYaw, yaw) / dt;
            _lastYaw = yaw;

            Rocking(pos, out float heave, out float pitch, out float roll);
            float heel = HeelDegrees ?? Mathf.Clamp(-yawRate * 0.12f * Mathf.Clamp01(Speed / 4f), -8f, 8f);
            // Storm: angles and height approach the samples by min(dt / 25 ms x Rocking, 1), Rocking 1 (near-instant)
            float k = Mathf.Clamp01(dt / 0.025f * RockingFactor);
            _heave = Mathf.Lerp(_heave, heave, k);
            _pitch = Mathf.Lerp(_pitch, pitch, k);
            _roll = Mathf.Lerp(_roll, roll, k);
            _heel = Mathf.Lerp(_heel, heel, 1 - Mathf.Exp(-dt * 1.2f));

            float sinkY = 0, sinkPitch = 0, sinkRoll = 0;
            if (_sinkTime >= 0)
            {
                _sinkTime += dt;
                float s = _sinkTime;
                // the original keeps the hull upright for the ~4 s before the respawn (own ship, capture 63-sinking); only then
                // does it list and go under. An NPC ship stays in the scene for the server's SinkSeconds (30 s), so it goes
                // down slowly enough to be watched: lists over ~5 s, settles by the stern and is under, masts and all, after
                // about 15 s (it used to drop out of sight within 3 s of listing, which read as "the ship just vanishes";
                // audit 2026-12-12) [OpenVCO timing: no capture of an NPC ship going under exists]
                float late = Mathf.Max(0f, s - 3f);
                sinkRoll = Mathf.Min(25f, late * 5f);
                sinkPitch = -Mathf.Min(18f, late * 2f);
                float depth = Model != null ? Model.Height + 2f : 20f;
                sinkY = -Mathf.Min(0.6f, s * 0.15f) - Mathf.Min(depth, late * late * 0.12f);
            }
            _motion.localPosition = new Vector3(0, _heave + sinkY, 0);
            _motion.localRotation = Quaternion.Euler(_pitch + sinkPitch, 0, _roll + _heel + sinkRoll);

            bool underway = Speed > 0.6f && _sinkTime < 0;
            float target = _sinkTime < 0 ? Speed : 0f;
            WakeSpeed = target > WakeSpeed ? Mathf.Lerp(WakeSpeed, target, 1 - Mathf.Exp(-dt * 3f)) : Mathf.Lerp(WakeSpeed, target, 1 - Mathf.Exp(-dt * 0.35f));
            // enhanced water: the wake and the bow wave are part of the sea surface (ShipWakes); the trail and the 0.70
            // seafoam band stay with the faithful water
            bool enhanced = WaterQuality.IsEnhanced && OceanWaves.Enhanced;
            if (_wake) _wake.emitting = underway && DisplayOptions.ShipTrails && !enhanced;
            // the original's splash band round the bow and along the sides (Seafoam.dll, seafoam/<id>f.gm): fades in with the
            // speed and its foam texture runs aft
            if (Model != null && Model.Seafoam != null)
            {
                float foamK = _sinkTime < 0 ? Mathf.Clamp01((Speed - 1f) / 5f) * FoamMax : 0f;
                // enhanced water: rougher seas throw more spray round the bow
                if (OceanWaves.Enhanced) foamK = Mathf.Min(1f, foamK * (1f + 0.45f * OceanWaves.WaveHeight));
                _foamAlpha = Mathf.Lerp(_foamAlpha, foamK, 1 - Mathf.Exp(-dt * 2f));
                _foamScroll += dt * (0.05f + Speed * 0.04f);
                _foamBlock ??= new MaterialPropertyBlock();
                // lit with the scene: the night sea keeps it dim
                float lit = Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(Shader.GetGlobalFloat("_VcoDarkness")));
                _foamBlock.SetColor("_BaseColor", new Color(lit, lit, lit, _foamAlpha));
                _foamBlock.SetVector("_BaseMap_ST", new Vector4(1f, 1f, 0f, _foamScroll));
                Model.Seafoam.SetPropertyBlock(_foamBlock);
                Model.Seafoam.enabled = _foamAlpha > 0.02f && !enhanced;
            }
            if (_spray != null)
            {
                float rate = underway ? SprayRate * Mathf.Clamp01((Speed - 1f) / 8f) : 0f;
                // enhanced: spray only at speed, a little more in rough water
                if (enhanced) rate = underway ? SprayRate * 0.6f * Mathf.Clamp01((Speed - 4f) / 6f) * (1f + 0.3f * OceanWaves.WaveHeight) : 0f;
                float lit2 = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(Shader.GetGlobalFloat("_VcoDarkness")));
                if (rate > 0f) CullSprayInHull();
                foreach (var ps in _spray)
                {
                    var em = ps.emission; em.rateOverTime = rate;
                    var mn = ps.main; mn.startColor = new Color(0.86f * lit2, 0.93f * lit2, 1f * lit2, 0.7f);
                }
            }

        }
    }

    /// <summary>Soft white foam discs lying on the water round a sinking hull (0.70 capture 63-sinking: 3-6 m patches
    /// beside the ship), fading in quickly and out after several seconds.</summary>
    public sealed class SinkFoam : MonoBehaviour
    {
        static Material _mat;
        static Mesh _quad;
        float _born, _life, _size;
        MaterialPropertyBlock _block;
        Renderer _r;

        static Texture2D Disc()
        {
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "sink foam", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float noise = Mathf.PerlinNoise(x * 0.18f, y * 0.18f);
                float a = Mathf.Clamp01((1f - r) * 2.2f) * (0.55f + 0.45f * noise);
                px[y * n + x] = new Color32(235, 240, 240, (byte)(a * 255));
            }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        public static void Spawn(Vector3 centre, float radius, int count)
        {
            if (_quad == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Quad);
                _quad = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }
            if (_mat == null)
            {
                _mat = new Material(Shader.Find("OpenVCO/Particle")) { name = "sink foam" };
                _mat.SetTexture("_BaseMap", Disc());
                _mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _mat.renderQueue = 3050;
            }
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("sink foam");
                go.AddComponent<MeshFilter>().sharedMesh = _quad;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = _mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                var f = go.AddComponent<SinkFoam>();
                f._r = r;
                f._block = new MaterialPropertyBlock();
                float ang = (i + Random.value * 0.6f) / count * Mathf.PI * 2f;
                float dist = radius * Random.Range(0.75f, 1.25f);
                go.transform.position = centre + new Vector3(Mathf.Cos(ang) * dist, 0, Mathf.Sin(ang) * dist);
                go.transform.rotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0);
                f._size = Random.Range(3f, 5.5f);
                go.transform.localScale = Vector3.one * 0.1f;
                f._born = Time.time + i * 0.25f;
                f._life = Random.Range(7f, 10f);
            }
        }

        void Update()
        {
            float age = Time.time - _born;
            if (age > _life) { Destroy(gameObject); return; }
            float grow = Mathf.Clamp01(age / 0.8f);
            transform.localScale = Vector3.one * Mathf.Max(0.1f, _size * (0.4f + 0.6f * grow));
            var p = transform.position;
            p.y = OceanWaves.Height(p.x, p.z) + 0.08f;
            transform.position = p;
            float a = Mathf.Clamp01(age / 0.4f) * Mathf.Clamp01((_life - age) / 2f) * 0.8f;
            _block.SetColor("_BaseColor", new Color(1, 1, 1, a));
            _r.SetPropertyBlock(_block);
        }
    }

    /// <summary>White debris floating round a sinking hull for a few seconds (the original's wreck flotsam, second audit
    /// section 18): small planks and crates riding the waves, fading out.</summary>
    public sealed class Flotsam : MonoBehaviour
    {
        static Material _mat;
        static Mesh _cube;
        float _born, _life, _spin, _phase;
        Vector3 _drift;
        MaterialPropertyBlock _block;
        Renderer _r;
        Color _colour;

        public static void Scatter(Vector3 centre, float radius, int count)
        {
            if (_cube == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _cube = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }
            if (_mat == null) _mat = new Material(Shader.Find("OpenVCO/Line")) { name = "flotsam" };
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("flotsam");
                go.AddComponent<MeshFilter>().sharedMesh = _cube;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = _mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var f = go.AddComponent<Flotsam>();
                f._r = r;
                f._block = new MaterialPropertyBlock();
                f._colour = Random.value < 0.7f ? new Color(0.86f, 0.84f, 0.78f) : new Color(0.45f, 0.33f, 0.2f);
                var off = Random.insideUnitCircle * radius;
                go.transform.position = centre + new Vector3(off.x, 0, off.y);
                go.transform.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
                go.transform.localScale = Random.value < 0.6f ? new Vector3(Random.Range(0.8f, 1.8f), 0.12f, Random.Range(0.18f, 0.3f)) : Vector3.one * Random.Range(0.35f, 0.6f);
                f._born = Time.time;
                f._life = Random.Range(5f, 8f);
                f._spin = Random.Range(-12f, 12f);
                f._phase = Random.Range(0f, 6.28f);
                f._drift = new Vector3(off.x, 0, off.y).normalized * Random.Range(0.2f, 0.6f);
            }
        }

        void Update()
        {
            float age = Time.time - _born;
            if (age > _life) { Destroy(gameObject); return; }
            var p = transform.position + _drift * Time.deltaTime;
            p.y = OceanWaves.Height(p.x, p.z) + 0.05f + Mathf.Sin(Time.time * 1.7f + _phase) * 0.05f;
            transform.position = p;
            transform.Rotate(0, _spin * Time.deltaTime, 0, Space.World);
            var c = _colour;
            c.a = Mathf.Clamp01((_life - age) / 1.5f);
            _block.SetColor("_Color", c * new Color(1, 1, 1, 1));
            _r.SetPropertyBlock(_block);
            if (c.a < 0.5f) transform.position -= Vector3.up * (0.5f - c.a) * 0.4f;
        }
    }
}
