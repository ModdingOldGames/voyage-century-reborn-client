using OpenVCO.Core;
using UnityEngine;

namespace OpenVCO.CameraRig
{
    /// <summary>
    /// The original follow camera (vidicon.ini + Core.INI). Land: [main] DefaultDistance 11.0141 / DefaultAngle 681 mrad /
    /// CameraH 2 with the scene class ([little] 6, [big] 12, [huge] 200) as the far limit; pitch MinAngle..MaxAngle
    /// (500..1200 mrad = 29..69 deg); the audit measured a ~2x zoom range (character 85..170 px high) in ~6 smooth notches,
    /// so the near limit is half the far one and a notch is camtransstep (1 unit). At low pitch the camera comes closer to
    /// the character. Sea: the ship model's section (MinDistance / DefaultDistance / DefaultAngle / CameraH) with the
    /// [huge] far limit. Keys: Left/Right arrows yaw (camrotateinit 0.5 rad/s accelerating by camrotatestep), W/Up and
    /// S/Down move the camera in/out (camtransinit 3 units/s, +camtransstep/s). Collision (<see cref="CameraPatches"/>): with
    /// the Control Panel OPERATION option "Camera collision" (default Yes) the camera stops in front of the solid geometry
    /// of every land scene, towns included - pulled in at once when something comes between, eased back out slowly - and
    /// never goes below the ground or the sea; small occluders are dithered by the scene shader ("Fade objects in the way").
    /// With No it behaves as the original: IsCamPatch walls in caves, interiors and the wild only, towns and the sea free.
    /// "Free camera" (default Yes; No = the 0.70 limits, set by WorldController) widens pitch and zoom; "Camera follows
    /// behind" turns the view behind a moving player. Drag and wheel come from WorldController (they depend on the
    /// OPERATION mapping).
    /// </summary>
    public sealed class OrbitCamera : MonoBehaviour
    {
        public Transform Target;
        /// <summary>Wanted distance (wheel / keys change it); the camera eases towards it.</summary>
        public float Distance = 11f, MinDistance = 6f, MaxDistance = 12f;
        public float Yaw = 0f, Pitch = 39f, MinPitch = 28.6f, MaxPitch = 68.8f;
        public float HeightOffset = 2f;
        /// <summary>Land view angle from the feet orbit (see LateUpdate); off = the view looks down at Pitch.</summary>
        public static bool FeetOrbit = true;
        /// <summary>Interior scenes: the view looks down at Pitch from the focus (no feet orbit).</summary>
        public bool InteriorView;
        /// <summary>Wheel notch in world units (Core.INI camtransstep).</summary>
        public float ZoomStep = 1f;
        /// <summary>Degrees per pixel of camera drag.</summary>
        public float DragSpeed = 0.3f;
        /// <summary>Land camera: pull in at low pitch (sea cameras keep the distance).</summary>
        public bool CloserAtLowPitch = true;
        public float TransInit = 3f, TransStep = 1f, RotateInit = 0.5f, RotateStep = 0.2f;
        public Vector3 FreeLookPoint;
        /// <summary>Free camera: a wheel notch / key hold changes the distance by a share of itself (smooth from 1.5 m over the
        /// shoulder to far away) instead of fixed camtransstep units.</summary>
        public bool ProportionalZoom;
        /// <summary>Free camera: below this distance the feet-orbit flattening fades out, so close views look over the
        /// shoulder instead of up from the feet (0 = always the full feet orbit, as the original).</summary>
        public float FeetOrbitNear;
        /// <summary>Option "Camera follows behind": while the followed object moves, the yaw eases behind it.</summary>
        public static bool FollowBehind;
        /// <summary>World map: the pitch follows the zoom, from PitchNear at MinDistance to PitchFar at MaxDistance (the
        /// [test] class allows no pitch change; side-by-side fits of audit 3 at the same spot: ~61 deg at the default distance
        /// 20 (180-ocean-59) and ~40-45 deg zoomed in to ~12.5 (182-ocean-ship-zoom)). NaN = off.</summary>
        public float PitchNear = float.NaN, PitchFar = float.NaN;
        /// <summary>World map with the free camera: a tilt of the player's own (drag, Shift + wheel) takes the pitch over from the
        /// zoom and keeps it (<see cref="OwnAngle"/>) until <see cref="ResetView"/>. Without: the pitch follows the zoom, as the original.</summary>
        public bool AllowOwnAngle;
        public bool OwnAngle;
        /// <summary>The world map is shown at the player's own angle (EntityView: the markers near the lens shrink).</summary>
        public static bool MapTilted { get; private set; }
        /// <summary>World map: distance of the default view (<see cref="ResetView"/>).</summary>
        public float DefaultDistance = 20f;
        /// <summary>How far a drag has to tilt before it counts as a tilt: turning the view alone keeps the default angle.</summary>
        const float OwnAngleFrom = 3f;
        float _tiltWish, _landClear = 1000f;
        /// <summary>World map, own angle: degrees the view is raised over a coast or rock in the way, eased; the player's Pitch
        /// itself stays, so the view sinks back behind it.</summary>
        public float LandLift { get; private set; }
        /// <summary>Share of the picture that near land may cover before the view rises [estimate, chosen by eye].</summary>
        public static float LandCoverMax = 0.2f;
        const float LiftStep = 6f, LiftTop = 60f;
        float _liftTo, _liftSpeed, _liftAt, _sinkAfter, _floorLift;

        /// <summary>The least rise (steps of 6 degrees) from which the ship is in sight and no near land fills the view.</summary>
        float WantedLift(Vector3 focus, float d)
        {
            var lens = GetComponent<Camera>();
            float fov = lens != null ? lens.fieldOfView : 55f, aspect = lens != null ? lens.aspect : 1.78f;
            for (float lift = 0f; ; lift += LiftStep)
            {
                if (Pitch + lift >= LiftTop) return Mathf.Max(0f, LiftTop - Pitch);
                var view = Quaternion.Euler(Pitch + lift, Yaw, 0f);
                var at = focus - view * Vector3.forward * d;
                if (CameraPatches.MapFloor(at) > at.y + (lift > 0f ? 0f : 0.7f) || CameraPatches.MapClear(focus, at) < d - 0.05f) continue;
                if (CameraPatches.MapCover(at, view, d, fov, aspect) <= LandCoverMax) return lift;
            }
        }
        bool _resetting;

        void ChangePitch(float degrees)
        {
            if (!float.IsNaN(PitchNear) && !OwnAngle)
            {
                if (!AllowOwnAngle) return;
                _tiltWish += degrees;
                if (Mathf.Abs(_tiltWish) < OwnAngleFrom) return;
                degrees = _tiltWish;
                OwnAngle = true;
            }
            _tiltWish = 0f;
            _resetting = false;
            Pitch = Mathf.Clamp(Pitch + degrees, MinPitch, MaxPitch);
        }

        /// <summary>World map: back to the default view (north up, default distance, the pitch follows the zoom again).</summary>
        public void ResetView()
        {
            if (float.IsNaN(PitchNear)) return;
            OwnAngle = false;
            _tiltWish = 0f;
            _resetting = true;
            Distance = Mathf.Clamp(DefaultDistance, MinDistance, MaxDistance);
        }

        /// <summary>The one the player talks to (UI/TalkStage): the view turns a little, so that both stand in the free part of the
        /// screen, whose middle is at TalkAt (-1 left edge .. 1 right edge). Where a wall holds the camera right behind the
        /// player it looks from another side meanwhile. All of it is undone after the talk; turning or zooming by hand during the talk wins.</summary>
        public static Transform TalkWith;
        public static float TalkAt;
        const float TalkDistance = 7f;
        Transform _talkWith;
        float _talk, _talkTurn, _talkSide, _talkSideTo, _talkSince = -100f, _zoomedAt = -100f;

        /// <summary>Eases towards the talk's view and back; the swing to another side is added to the yaw.</summary>
        void TickTalk(float dt)
        {
            bool on = TalkWith != null && Target != null && float.IsNaN(PitchNear) && (TalkWith.position - Target.position).sqrMagnitude < 100f;
            if (on && TalkWith != _talkWith) _talkSideTo = RoomySide();
            if (on && TalkWith != _talkWith) _talkSince = Time.unscaledTime;
            _talkWith = on ? TalkWith : null;
            if (!on) _talkSideTo = 0f;
            else if (_manualAt > _talkSince && _talkSide != 0f)
            {
                // the player turned the view: it stays where it is now
                Yaw += _talkSide;
                _talkSide = _talkSideTo = 0f;
            }
            _talk = Mathf.MoveTowards(_talk, on ? 1f : 0f, dt / 0.5f);
            _talkSide = Mathf.MoveTowards(_talkSide, _talkSideTo, Mathf.Max(20f, Mathf.Abs(_talkSideTo - _talkSide) * 5f) * dt);
        }

        /// <summary>How far to swing round the player for a view that no wall cuts short and that the other one does not stand in
        /// the way of: 0 when this one is good enough.</summary>
        float RoomySide()
        {
            float want = InteriorView && _dist > 0f ? Mathf.Clamp(_dist, 3f, TalkDistance) : TalkDistance;
            var toOther = TalkWith.position - Target.position;
            toOther.y = 0f;
            toOther.Normalize();
            var focus = Target.position + Vector3.up * HeightOffset;
            float best = 0f, most = 0f;
            for (int i = 0; i <= 18; i++)
            {
                float side = (i % 2 == 0 ? 1f : -1f) * ((i + 1) / 2) * 20f;
                var back = Quaternion.Euler(Pitch * 0.75f, Yaw + side, 0f) * Vector3.back;
                float clear = CameraPatches.Count == 0 ? want : CameraPatches.Clamp(focus, focus + back * want);
                // between the camera and the player he would fill the picture or be cut off at its foot
                if (Vector3.Dot(new Vector3(back.x, 0f, back.z).normalized, toOther) > 0.5f) clear *= 0.4f;
                if (clear > want - 0.8f) return side;
                if (clear > most + 0.5f) { most = clear; best = side; }
            }
            return best;
        }

        /// <summary>Mazes and passages: instead of coming close when a wall is behind it, the camera rises and looks down more
        /// steeply, as far as the ceiling or the open top leaves room.</summary>
        public static bool RiseAtWalls = true;
        /// <summary>Degrees the view is raised at the moment, eased; the player's own Pitch stays.</summary>
        public float WallRise { get; private set; }
        readonly WallRise _rise = new WallRise();
        float _riseSpeed;

        Vector3 _focusShift, _focusSpeed;

        /// <summary>Out of rock that leans over the captain: eased, but never a frame inside it.</summary>
        Vector3 OutOfRock(Vector3 focus, float dt)
        {
            if (!CameraPatches.Passages) return _focusShift = _focusSpeed = Vector3.zero;
            var to = CameraPatches.FocusShift(Target.position, focus, Vector3.zero, FreeFocus.Room);
            _focusShift = Vector3.SmoothDamp(_focusShift, to, ref _focusSpeed, 0.2f, 10f, Mathf.Max(dt, 1e-4f));
            return CameraPatches.FocusShift(Target.position, focus, _focusShift, FreeFocus.Least);
        }

        void TickRise(Vector3 focus, float pitch, float d, float dt)
        {
            bool on = RiseAtWalls && CameraPatches.Passages && Target != null && CameraPatches.Count > 0;
            if (!on && _rise.To == 0f && WallRise == 0f) return;
            float to = _rise.Tick(on, (p, length) => CameraPatches.Clamp(focus, focus - Quaternion.Euler(p, Yaw + _talkSide, 0f) * Vector3.forward * length), pitch, d, Time.unscaledTime);
            WallRise = Mathf.SmoothDamp(WallRise, to, ref _riseSpeed, 0.4f, 90f, Mathf.Max(dt, 1e-4f));
            if (to == 0f && WallRise < 0.02f) WallRise = _riseSpeed = 0f;
        }

        float _dist = -1f;
        float _yawHold, _transHold, _clear = 1000f, _manualAt = -10f, _holdUntil;
        /// <summary>Fastest the collision lets the camera move back out (m/s); pulling in is never limited.</summary>
        public static float OutSpeed = 12f;
        Transform _lastTarget;
        Vector3 _lastTargetPos;

        public float CurrentDistance => _dist;

        static float _shakeUntil, _shakeAmp;

        /// <summary>A short jolt of the follow camera (a ram or a heavy hit on the own ship).</summary>
        public static void Shake(float amplitude, float seconds)
        {
            _shakeAmp = Mathf.Max(amplitude, Time.unscaledTime < _shakeUntil ? _shakeAmp : 0f);
            _shakeUntil = Time.unscaledTime + seconds;
        }

        public void Orbit(Vector2 pixels)
        {
            Yaw += pixels.x * DragSpeed;
            ChangePitch(-pixels.y * DragSpeed);
            _manualAt = Time.unscaledTime;
        }

        /// <summary>Pitch change in degrees (Shift + wheel with the free camera).</summary>
        public void Tilt(float degrees)
        {
            ChangePitch(degrees);
            _manualAt = Time.unscaledTime;
        }

        public void Zoom(float notches)
        {
            _zoomedAt = Time.unscaledTime;
            if (ProportionalZoom) Distance = Mathf.Clamp(Distance * Mathf.Pow(0.87f, notches), MinDistance, MaxDistance);
            else Distance = Mathf.Clamp(Distance - notches * ZoomStep, MinDistance, MaxDistance);
        }

        void Start()
        {
            // the collision sphere (0.3 m) must stay outside the near plane's corners
            var cam = GetComponent<Camera>();
            if (cam != null && cam.nearClipPlane > 0.1f) cam.nearClipPlane = 0.1f;
        }

        /// <summary>Snap the eased distance (scene change).</summary>
        public void Snap() => _dist = Distance;

        void LateUpdate()
        {
            MapTilted = AllowOwnAngle && OwnAngle && Target != null;
            var kb = VcoInput.Keys;
            bool typing = UI.VcoUi.Typing;
            float dt = Time.unscaledDeltaTime;
            if (kb != null && !typing)
            {
                // aboard ship the arrows are the helm and the sails (Game/ShipKeys); with Shift they stay the camera's
                bool timber = UI.UiPanel.AnyArrows() || Game.ShipKeys.Aboard && !VcoInput.Shift(kb);
                float yawDir = timber ? 0f : (kb.leftArrowKey.isPressed ? -1f : 0f) + (kb.rightArrowKey.isPressed ? 1f : 0f);
                if (yawDir != 0f)
                {
                    _yawHold += dt;
                    float speed = Mathf.Min(RotateInit + RotateStep * _yawHold * 5f, 3f);
                    Yaw += yawDir * speed * Mathf.Rad2Deg * dt;
                }
                else _yawHold = 0f;
                // the arrow keys belong to the conversation window while it is open
                bool arrows = !timber && !UI.NpcDialogPanel.TakesArrows;
                if (Target != null)
                {
                    float inDir = (kb.wKey.isPressed || arrows && kb.upArrowKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed || arrows && kb.downArrowKey.isPressed ? 1f : 0f);
                    if (inDir != 0f)
                    {
                        _transHold += dt;
                        float speed = (TransInit + TransStep * _transHold) * (ProportionalZoom ? Mathf.Clamp(Distance / 8f, 0.3f, 8f) : Mathf.Max(1f, MaxDistance / 12f));
                        Distance = Mathf.Clamp(Distance - inDir * speed * dt, MinDistance, MaxDistance);
                    }
                    else _transHold = 0f;
                }
                else
                {
                    // Free-fly for scene inspection when nothing is followed (development).
                    var fwd = Quaternion.Euler(0, Yaw, 0) * Vector3.forward;
                    var right = Quaternion.Euler(0, Yaw, 0) * Vector3.right;
                    float s = (VcoInput.Shift(kb) ? 60f : 15f) * dt;
                    if (kb.wKey.isPressed) FreeLookPoint += fwd * s;
                    if (kb.sKey.isPressed) FreeLookPoint -= fwd * s;
                    if (kb.dKey.isPressed) FreeLookPoint += right * s;
                    if (kb.aKey.isPressed) FreeLookPoint -= right * s;
                    if (kb.eKey.isPressed) FreeLookPoint += Vector3.up * s;
                    if (kb.qKey.isPressed) FreeLookPoint -= Vector3.up * s;
                }
            }
            Distance = Mathf.Clamp(Distance, MinDistance, MaxDistance);
            if (_dist < 0f) _dist = Distance;
            // each notch glides (the original interpolates its zoom steps)
            _dist = Mathf.Lerp(_dist, Distance, 1f - Mathf.Exp(-8f * dt));
            float d = _dist;
            if (!float.IsNaN(PitchNear) && MaxDistance > MinDistance && !OwnAngle)
            {
                float follow = Mathf.Lerp(PitchNear, PitchFar, Mathf.InverseLerp(MinDistance, MaxDistance, d));
                if (_resetting)
                {
                    // the view glides back
                    float k = 1f - Mathf.Exp(-6f * dt);
                    Pitch = Mathf.Lerp(Pitch, follow, k);
                    Yaw = Mathf.LerpAngle(Yaw, 0f, k);
                    if (Mathf.Abs(Pitch - follow) < 0.1f && Mathf.Abs(Mathf.DeltaAngle(Yaw, 0f)) < 0.1f) { _resetting = false; Yaw = 0f; }
                }
                else Pitch = follow;
            }
            if (CloserAtLowPitch && MaxPitch > MinPitch)
            {
                // only the lowest pitches pull in (down to half the distance at MinAngle)
                float t = Mathf.InverseLerp(MinPitch, MinPitch + (MaxPitch - MinPitch) * 0.25f, Pitch);
                d *= Mathf.Lerp(0.5f, 1f, t);
            }
            TickTalk(dt);
            float talk = Mathf.SmoothStep(0f, 1f, _talk);
            // close up, the two do not fit beside the window
            if (talk > 0f && !InteriorView && _zoomedAt < _talkSince) d = Mathf.Lerp(d, Mathf.Max(d, Mathf.Min(TalkDistance, MaxDistance)), talk);
            Vector3 focus = Target != null ? Target.position + Vector3.up * HeightOffset : FreeLookPoint;
            if (Target != null)
            {
                // "Camera follows behind": ease the yaw behind a moving player / ship (not right after a manual orbit)
                if (FollowBehind && _lastTarget == Target && dt > 0f)
                {
                    var v = (Target.position - _lastTargetPos) / dt;
                    v.y = 0f;
                    float speed = v.magnitude;
                    if (speed > 0.8f && speed < 60f && Time.unscaledTime - _manualAt > 1.2f)
                        Yaw = Mathf.LerpAngle(Yaw, Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-1.6f * dt));
                }
                _lastTarget = Target;
                _lastTargetPos = Target.position;
                focus += OutOfRock(focus, dt);
            }
            // Land: DefaultAngle (681 mrad) is the camera's elevation seen from the character's feet while it looks at the
            // point CameraH above them, so the view itself is flatter (11 m, 39 deg -> 29.9 deg): the 0.70 Athens Port
            // captures show the sea horizon near the top edge and the beach as a narrow strip (audit 74.1), which the old
            // pivot-at-CameraH orbit (39 deg straight down at the focus) hid under a wide band of sand
            float viewPitch = Pitch;
            if (Target != null && OwnAngle)
            {
                // looked up ten times a second; down again only when the lower view has been free for a while (no bobbing along a
                // ragged coast), and always eased
                if (Time.unscaledTime >= _liftAt)
                {
                    float want = WantedLift(focus, d);
                    _liftAt = Time.unscaledTime + 0.1f;
                    if (want >= _liftTo) { _liftTo = want; _sinkAfter = Time.unscaledTime + 0.6f; }
                    else if (Time.unscaledTime >= _sinkAfter) _liftTo = Mathf.Max(want, _liftTo - LiftStep);
                }
                LandLift = Mathf.SmoothDamp(LandLift, _liftTo, ref _liftSpeed, 0.45f, 60f, Mathf.Max(dt, 1e-4f));
            }
            else if (LandLift != 0f) { LandLift = Mathf.MoveTowards(LandLift, 0f, 60f * dt); _liftTo = _liftSpeed = 0f; }
            viewPitch += LandLift;
            // (ships too: vidicon [20110nn] DefaultDistance 50 / DefaultAngle 700 / CameraH 5-20 give a 30-35 deg view, as the
            // 0.70 offshore captures show the horizon; the world map keeps its fitted pitch)
            if (Target != null && FeetOrbit && float.IsNaN(PitchNear) && !InteriorView)
            {
                float h = HeightOffset;
                if (FeetOrbitNear > 1f) h *= Mathf.Clamp01((d - 1f) / (FeetOrbitNear - 1f));
                viewPitch = Mathf.Atan2(d * Mathf.Sin(Pitch * Mathf.Deg2Rad) - h, d * Mathf.Cos(Pitch * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
            }
            TickRise(focus, viewPitch, d, dt);
            viewPitch += WallRise;
            var rot = Quaternion.Euler(viewPitch, Yaw + _talkSide, 0);
            var pos = focus - rot * Vector3.forward * d;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            bool collide = Target != null && CameraPatches.Count > 0;
            // never below the ground or the sea: the camera is lifted, the view keeps its angle (a low pitch then looks up
            // past the player at buildings and masts); only with collision or the free camera's low pitches
            if (Target != null && (collide || MinPitch < 10f))
            {
                float floor = CameraPatches.Floor(pos, focus);
                CameraPatches.LastFloorLift = Mathf.Max(0f, floor - pos.y);
                if (pos.y < floor) pos.y = floor;
            }
            // world map at the player's own angle: the coast's hills stop the camera, and it stays above them
            if (Target != null && OwnAngle)
            {
                float len = Vector3.Distance(pos, focus);
                float clear = CameraPatches.MapClear(focus, pos);
                _landClear = clear < _landClear ? Mathf.Lerp(Mathf.Min(_landClear, len), clear, 1f - Mathf.Exp(-9f * dt)) : Mathf.Min(clear, Mathf.Lerp(_landClear, clear, 1f - Mathf.Exp(-2.5f * dt)) + 0.2f * dt);
                if (_landClear < len) pos = focus + (pos - focus) * (_landClear / len);
                // the ground under the camera, eased as well: a cliff passing below lifts the view, it does not throw it
                float floor = CameraPatches.MapFloor(pos);
                float up = Mathf.Max(0f, floor - pos.y);
                _floorLift = Mathf.Lerp(_floorLift, up, 1f - Mathf.Exp((up > _floorLift ? -12f : -2.5f) * dt));
                pos.y = Mathf.Max(pos.y + _floorLift, World.OceanWaves.SeaLevel + CameraPatches.WaterClearance);
            }
            else { _landClear = 1000f; _floorLift = 0f; }
            if (collide)
            {
                Vector3 off = pos - focus;
                float len = off.magnitude;
                float clear = CameraPatches.Clamp(focus, pos);
                // a wider sphere sees walls coming before the camera reaches them: the camera glides in towards that (fast),
                // and the real sphere is a hard limit (never a frame inside a wall: a wall that cuts in at once pulls the
                // camera in at once); it eases back out slowly, so a passing corner does not make it pop
                float soft = Mathf.Min(clear, CameraPatches.Clamp(focus, pos, CameraPatches.CurrentRadius + CameraPatches.SoftMargin * CameraRig.WallRise.SoftShare(WallRise, viewPitch)));
                CameraPatches.LastLength = len; CameraPatches.LastClear = clear;
                if (_clear > len) _clear = soft;
                else if (soft < _clear - 0.01f) { _clear = Mathf.Lerp(_clear, soft, 1f - Mathf.Exp(-14f * dt)); _holdUntil = Time.unscaledTime + 0.35f; }
                else if (Time.unscaledTime >= _holdUntil)
                {
                    // out: exponential, at most OutSpeed m/s (a wide gap does not swoop the camera back)
                    float next = Mathf.Lerp(_clear, soft, 1f - Mathf.Exp(-2.5f * dt));
                    _clear = Mathf.Min(next, _clear + OutSpeed * dt);
                }
                _clear = Mathf.Min(_clear, clear);
                if (_clear < len - 0.001f && len > 0.001f) pos = focus + off * (_clear / len);
                CameraPatches.Trace(len, clear, _clear, Vector3.Distance(pos, focus));
            }
            else _clear = 1000f;
            if (Target != null) CameraPatches.SetFade(CameraPatches.FadeActive, pos, Target.position + Vector3.up * (HeightOffset * 0.6f), Target.position);
            else CameraPatches.SetFade(false, pos, pos, pos);
            if (collide) CameraPatches.Account(System.Diagnostics.Stopwatch.GetTimestamp() - t0);
            float left = _shakeUntil - Time.unscaledTime;
            if (left > 0f)
            {
                float a = _shakeAmp * Mathf.Clamp01(left * 2f);
                pos += new Vector3(Mathf.PerlinNoise(Time.unscaledTime * 25f, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, Time.unscaledTime * 25f) - 0.5f, Mathf.PerlinNoise(Time.unscaledTime * 21f, 5.1f) - 0.5f) * (2f * a);
            }
            if (_talkWith != null)
            {
                // turn the view on the spot (nothing gets in the way of that) until the middle between the two is where it should be
                var lens = GetComponent<Camera>();
                var seen = Quaternion.Inverse(rot) * ((Target.position + _talkWith.position) / 2f + Vector3.up - pos);
                float half = lens != null ? Mathf.Tan(lens.fieldOfView * 0.5f * Mathf.Deg2Rad) * lens.aspect : 1f;
                float turn = (Mathf.Atan2(seen.x, Mathf.Max(1f, seen.z)) - Mathf.Atan(TalkAt * half)) * Mathf.Rad2Deg;
                _talkTurn = _talk < 0.05f ? turn : Mathf.Lerp(_talkTurn, turn, 1f - Mathf.Exp(-6f * dt));
            }
            if (talk > 0f) rot = Quaternion.Euler(viewPitch, Yaw + _talkSide + _talkTurn * talk, 0);
            transform.SetPositionAndRotation(pos, rot);
        }
    }
}
