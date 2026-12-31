using System.Globalization;
using OpenVCO.Game;
using OpenVCO.Net;
using UnityEngine;

namespace OpenVCO.CameraRig
{
    /// <summary>
    /// Scripted camera moves for trailers and showcase captures (QA bridge word "cine"). While a move runs the follow camera
    /// (<see cref="OrbitCamera"/>) is switched off and this one places the main camera every frame, so the move is smooth
    /// whatever rate the driver sends commands at. A move holds its last pose when it ends, until the next move or "cine off".
    /// <code>
    /// cine orbit &lt;s&gt; &lt;focus&gt; &lt;yaw0&gt; &lt;yaw1&gt; &lt;pitch0&gt; &lt;pitch1&gt; &lt;dist0&gt; &lt;dist1&gt; [h0 h1 [fov0 fov1 [ease]]]
    /// cine fly &lt;s&gt; &lt;x,y,z&gt; &lt;x,y,z&gt; &lt;look0&gt; &lt;look1&gt; [fov0 fov1 [ease]]
    /// cine off | cine hud 0|1 | cine where
    /// </code>
    /// focus / look: "self", "pack" (the player's own pack animal), an entity id, or "x,y,z" (an entity is followed while it moves, smoothed). Yaw and pitch in
    /// degrees as OrbitCamera (pitch &gt; 0 looks down). ease: io (default, smooth start and stop), lin, in, out.
    /// "cine hud 0" hides the game windows and HUD (VcoUi.HudHidden: the VcoUi canvas with its pop-ups, the level-up texts,
    /// the firing arcs, name plates with their bars, speech bubbles, damage and EXP numbers, target rings and move-order marks)
    /// and the cursor.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class CinematicCamera : MonoBehaviour
    {
        enum Mode { Off, Orbit, Fly }

        static CinematicCamera _instance;
        Mode _mode;
        float _start, _seconds, _fov0 = float.NaN, _fov1 = float.NaN, _savedFov = float.NaN;
        string _ease = "io";
        string _focus, _look0, _look1;
        float _yaw0, _yaw1, _pitch0, _pitch1, _dist0, _dist1, _h0, _h1;
        Vector3 _p0, _p1, _smoothFocus, _smoothLook0, _smoothLook1;
        bool _hasSmooth;
        OrbitCamera _orbit;
        Camera _cam;

        static float P(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        static string F(float f) => f.ToString("0.00", CultureInfo.InvariantCulture);
        static string V(Vector3 v) => F(v.x) + "," + F(v.y) + "," + F(v.z);

        static CinematicCamera Ensure()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("[OpenVCO CinematicCamera]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<CinematicCamera>();
            return _instance;
        }

        /// <summary>The bridge word (see the class summary); returns the reply line.</summary>
        public static string Command(string rest)
        {
            var w = Ensure();
            var p = rest.Trim().Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 0 || p[0] == "where") return w.Where();
            switch (p[0])
            {
                case "off":
                    w.Stop();
                    return "cine off";
                case "hud":
                {
                    bool on = p.Length < 2 || p[1] != "0";
                    OpenVCO.UI.VcoUi.HudHidden = !on;
                    Cursor.visible = on;
                    return "hud " + (on ? "on" : "off");
                }
                case "orbit":
                {
                    if (p.Length < 9) return "usage: cine orbit <s> <focus> <yaw0> <yaw1> <pitch0> <pitch1> <dist0> <dist1> [h0 h1 [fov0 fov1 [ease]]]";
                    w._seconds = Mathf.Max(0.01f, P(p[1]));
                    w._focus = p[2];
                    w._yaw0 = P(p[3]); w._yaw1 = P(p[4]);
                    w._pitch0 = P(p[5]); w._pitch1 = P(p[6]);
                    w._dist0 = P(p[7]); w._dist1 = P(p[8]);
                    w._h0 = p.Length > 9 ? P(p[9]) : 1.6f;
                    w._h1 = p.Length > 10 ? P(p[10]) : w._h0;
                    w._fov0 = p.Length > 11 ? P(p[11]) : float.NaN;
                    w._fov1 = p.Length > 12 ? P(p[12]) : w._fov0;
                    w._ease = p.Length > 13 ? p[13] : "io";
                    w.Begin(Mode.Orbit);
                    return "orbit " + w._seconds + " s round " + w._focus;
                }
                case "fly":
                {
                    if (p.Length < 6) return "usage: cine fly <s> <x,y,z> <x,y,z> <look0> <look1> [fov0 fov1 [ease]]";
                    w._seconds = Mathf.Max(0.01f, P(p[1]));
                    if (!TryPoint(p[2], out w._p0) || !TryPoint(p[3], out w._p1)) return "bad point";
                    w._look0 = p[4]; w._look1 = p[5];
                    w._fov0 = p.Length > 6 ? P(p[6]) : float.NaN;
                    w._fov1 = p.Length > 7 ? P(p[7]) : w._fov0;
                    w._ease = p.Length > 8 ? p[8] : "io";
                    w.Begin(Mode.Fly);
                    return "fly " + w._seconds + " s";
                }
                default:
                    return "unknown cine word " + p[0];
            }
        }

        static bool TryPoint(string s, out Vector3 v)
        {
            v = default;
            var c = s.Split(',');
            if (c.Length != 3) return false;
            v = new Vector3(P(c[0]), P(c[1]), P(c[2]));
            return true;
        }

        /// <summary>A focus word now: "self", an entity id (its view) or "x,y,z"; false when it is not there.</summary>
        static bool Resolve(string what, out Vector3 at)
        {
            at = default;
            if (string.IsNullOrEmpty(what)) return false;
            if (what.IndexOf(',') >= 0) return TryPoint(what, out at);
            if (what == "pack")
            {
                if (!World.PackAnimals.Instance || !World.PackAnimals.Instance.All.TryGetValue(global::OpenVCO.Protocol.ProtocolConstants.SelfObjectId, out var own) || !own.View) return false;
                at = own.View.transform.position;
                return true;
            }
            int id;
            if (what == "self")
            {
                var cl = NetSession.Instance != null ? NetSession.Instance.Client : null;
                if (cl == null || cl.World.Self == null) return false;
                id = cl.World.Self.Id;
            }
            else if (!int.TryParse(what, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return false;
            var view = WorldController.Instance != null ? WorldController.Instance.ViewOf(id) : null;
            if (view == null) return false;
            at = view.transform.position;
            return true;
        }

        bool Acquire()
        {
            if (_cam != null && _cam.isActiveAndEnabled) return true;
            _cam = Camera.main;
            if (_cam == null) return false;
            _orbit = _cam.GetComponentInParent<OrbitCamera>();
            if (_orbit == null) _orbit = FindAnyObjectByType<OrbitCamera>();
            return true;
        }

        void Begin(Mode mode)
        {
            if (!Acquire()) return;
            if (_mode == Mode.Off) _savedFov = _cam.fieldOfView;
            _mode = mode;
            _start = Time.unscaledTime;
            _hasSmooth = false;
            if (_orbit != null) _orbit.enabled = false;
            CameraPatches.SetFade(false, Vector3.zero, Vector3.zero, Vector3.zero);
        }

        void Stop()
        {
            if (_mode == Mode.Off) return;
            _mode = Mode.Off;
            if (Acquire())
            {
                if (!float.IsNaN(_savedFov)) _cam.fieldOfView = _savedFov;
                if (_orbit != null) { _orbit.enabled = true; _orbit.Snap(); }
            }
        }

        string Where()
        {
            Acquire();
            Resolve("self", out var me);
            return "mode " + _mode + " t " + F(_mode == Mode.Off ? 0f : Mathf.Clamp01((Time.unscaledTime - _start) / _seconds))
                + (_cam != null ? " cam " + V(_cam.transform.position) + " fwd " + V(_cam.transform.forward) + " fov " + F(_cam.fieldOfView) : " no camera")
                + " self " + V(me);
        }

        float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            switch (_ease)
            {
                case "lin": return t;
                case "in": return t * t;
                case "out": return 1f - (1f - t) * (1f - t);
                // smootherstep: no jolt at either end, a long even middle
                default: return t * t * t * (t * (t * 6f - 15f) + 10f);
            }
        }

        static Vector3 Smooth(Vector3 current, Vector3 target, float dt, bool first) =>
            first ? target : Vector3.Lerp(current, target, 1f - Mathf.Exp(-5f * dt));

        void LateUpdate()
        {
            if (_mode == Mode.Off || !Acquire()) return;
            if (_orbit != null && _orbit.enabled) _orbit.enabled = false;
            float dt = Time.unscaledDeltaTime;
            float t = Ease((Time.unscaledTime - _start) / _seconds);
            if (!float.IsNaN(_fov0)) _cam.fieldOfView = Mathf.Lerp(_fov0, _fov1, t);
            bool first = !_hasSmooth;
            _hasSmooth = true;
            if (_mode == Mode.Orbit)
            {
                if (Resolve(_focus, out var f)) _smoothFocus = Smooth(_smoothFocus, f, dt, first);
                var focus = _smoothFocus + Vector3.up * Mathf.Lerp(_h0, _h1, t);
                var rot = Quaternion.Euler(Mathf.Lerp(_pitch0, _pitch1, t), Mathf.Lerp(_yaw0, _yaw1, t), 0f);
                _cam.transform.SetPositionAndRotation(focus - rot * Vector3.forward * Mathf.Lerp(_dist0, _dist1, t), rot);
            }
            else
            {
                if (Resolve(_look0, out var a)) _smoothLook0 = Smooth(_smoothLook0, a, dt, first);
                if (Resolve(_look1, out var b)) _smoothLook1 = Smooth(_smoothLook1, b, dt, first);
                var pos = Vector3.Lerp(_p0, _p1, t);
                var look = Vector3.Lerp(_smoothLook0, _smoothLook1, t) - pos;
                _cam.transform.SetPositionAndRotation(pos, look.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(look) : _cam.transform.rotation);
            }
        }
    }
}
