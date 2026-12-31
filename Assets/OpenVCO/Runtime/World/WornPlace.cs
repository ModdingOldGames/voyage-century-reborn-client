using System;
using System.Collections.Generic;
using OpenVCO.ItemModels;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Where a weapon hangs that is put away: at the hip or on the back, on one bone of the figure (StreamingAssets/OpenVCO/wear.man.json,
    /// wear.woman.json and wear_push_pose.json; wear_left.* for a short blade in its sheath at the right hip). All numbers come from the
    /// files, in the bone's own space: the base, a push straight off the body for this outfit's cloth, a pitch of the far end away from
    /// it, and at the hip a swing with the thigh. An outfit without an entry lies as measured on none: push and pitch 0.
    /// </summary>
    public sealed class WornPlace
    {
        /// <summary>How the weapon gives way to the cloth in one posture: metres off the body, and degrees its far end goes off it.</summary>
        public struct Lie
        {
            public float Push, Pitch;
            /// <summary>Degrees it hangs more slanting, its far end back and up (a long axe, HandAxe).</summary>
            public float Slant;
            /// <summary>One number is the metres alone.</summary>
            public static Lie Of(JsonValue v) => v.IsNumber ? new Lie { Push = v.Float() } : new Lie { Push = v["push"].Float(), Pitch = v["pitch"].Float() };
            public static Lie Sum(Lie a, Lie b) => new Lie { Push = a.Push + b.Push, Pitch = a.Pitch + b.Pitch, Slant = a.Slant + b.Slant };
            public static Lie Between(Lie a, Lie b, float t) => new Lie { Push = Mathf.Lerp(a.Push, b.Push, t), Pitch = Mathf.Lerp(a.Pitch, b.Pitch, t), Slant = Mathf.Lerp(a.Slant, b.Slant, t) };
        }

        static readonly string[] Postures = { "stand", "battle", "walk", "run" };
        const int Seated = 4; // after them: on a chair or bench

        /// <summary>The posture of a 0.70 clip, as an index of <see cref="Postures"/>: standing2 and 4 are the stands ready to fight,
        /// every clip that is none of these counts as standing, and one of sitting is the fifth.</summary>
        public static int PostureOf(string clip) => clip == null ? 0 : Sitting(clip) ? Seated
            : clip.StartsWith("walking", StringComparison.OrdinalIgnoreCase) ? 2 : clip.StartsWith("running", StringComparison.OrdinalIgnoreCase) ? 3
            : clip.Equals("standing2", StringComparison.OrdinalIgnoreCase) || clip.Equals("standing4", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        /// <summary>The four postures of one outfit, and the chair; an outfit nobody measured has none and lies at 0. Where nobody measured the
        /// chair (only pistols have it, from a file of their own) he sits as he stands.</summary>
        public static Lie[] Lies(JsonValue outfit, JsonValue seated = default)
        {
            var lies = new Lie[Seated + 1];
            for (int i = 0; i < Seated; i++) lies[i] = Lie.Of(outfit.IsObject ? outfit[Postures[i]] : outfit);
            lies[Seated] = seated.IsObject ? Lie.Of(seated) : lies[0];
            return lies;
        }

        /// <summary>What a single model needs besides, because it is thicker than its kind or lies otherwise (wear_model_push.json): model id, then
        /// "push" and "pitch" as for an outfit, once for all postures or by posture. No file, model or number: nothing is added.</summary>
        public void Add(JsonValue models, int model)
        {
            var own = models[model.ToString(System.Globalization.CultureInfo.InvariantCulture)];
            if (!own.Exists) return;
            bool all = own.IsNumber || own["push"].Exists || own["pitch"].Exists;
            var more = new Lie[Seated + 1];
            for (int i = 0; i < Seated; i++) more[i] = Lie.Of(all ? own : own[Postures[i]]);
            more[Seated] = !all && own["sit"].Exists ? Lie.Of(own["sit"]) : more[0];
            for (int i = 0; i < more.Length; i++) OfOutfit[i] = Lie.Sum(OfOutfit[i], more[i]);
        }

        /// <summary>An axe at the hip: its head keeps off the leg, and a long one off the ground.</summary>
        internal void Add(HandAxe.Shape axe, bool left)
        {
            for (int i = 0; i < OfOutfit.Length; i++) OfOutfit[i] = Lie.Sum(OfOutfit[i], new Lie { Pitch = axe.Off(left, _pivot), Slant = axe.Slant(i == Seated) });
        }

        static bool Sitting(string clip) => clip != null && clip.StartsWith("sitting", StringComparison.OrdinalIgnoreCase);

        /// <summary>The lie of this moment: it slides over when the posture changes.</summary>
        public sealed class Sliding
        {
            const float Seconds = .2f;
            int _posture = -1; // just put on: nothing to slide from
            Lie _lie, _from;
            float _slid;

            public void Reset() => _posture = -1;

            public Lie On(Lie[] lies, string clip)
            {
                int posture = PostureOf(clip);
                if (_posture < 0) _slid = Seconds;
                else if (posture != _posture) { _from = _lie; _slid = 0f; }
                else _slid += Time.deltaTime;
                _posture = posture;
                return _lie = _slid >= Seconds ? lies[posture] : Lie.Between(_from, lies[posture], Mathf.SmoothStep(0f, 1f, _slid / Seconds));
            }
        }

        /// <summary>A bone's turn in the figure's own space, before its root is mirrored (Transform.rotation cannot tell it).</summary>
        public static Quaternion Turned(Transform bone, Transform root)
        {
            var q = Quaternion.identity;
            for (var t = bone; t && t != root; t = t.parent) q = t.localRotation * q;
            return q;
        }

        /// <summary>The chest's level forward line there.</summary>
        public static Vector3 Forward(Transform chest, Transform root, Matrix4x4 bindpose)
        {
            var forward = Turned(chest, root) * Quaternion.Inverse(bindpose.inverse.rotation) * Vector3.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > .01f ? forward.normalized : Vector3.forward;
        }

        const float Widest = 1.25f; // radians of the thigh's swing that count

        /// <summary>The bone it hangs on: 3 at the hip, 12 on the back.</summary>
        public int Bone { get; private set; }
        /// <summary>At the hip, not on the back.</summary>
        public bool Hip => _thigh > 0;
        public Lie[] OfOutfit { get; private set; }
        /// <summary>The way from the grip to the far end, in the weapon's own space.</summary>
        public Vector3 Shaft => _tip.normalized;

        Vector3 _position, _tip, _outward, _pitchAxis, _swingAxis;
        Quaternion _rotation;
        float _pivot, _share, _shareBack, _thighRest;
        int _thigh; // the thigh's bone; 0: it does not swing

        /// <summary>The place of a kind of weapon on this figure, null when the file has none.</summary>
        /// <param name="file">wear.*.json or wear_left.*.json</param>
        /// <param name="pushes">wear_push_pose.json or wear_left_push_pose.json</param>
        /// <param name="chairs">wear_sidepistol_push_pose.json, whose "sit" is a pistol's lie on a chair</param>
        public static WornPlace Of(JsonValue file, JsonValue pushes, JsonValue chairs, string kind, int outfit)
        {
            if (!file.Exists) return null;
            if (file["version"].Int() != 1 || file["space"].Text("") != "bone") throw new FormatException("unknown version of the worn places");
            var p = file["places"][kind];
            if (!p.IsObject) return null;
            string wears = outfit.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var place = new WornPlace
            {
                Bone = p["bone"].Int(), _position = Vector(p["position"]), _rotation = Turn(p["rotation"]), _tip = Vector(p["tip"]), _pivot = p["pivot"].Float(),
                _outward = Vector(p["outward"]), _pitchAxis = Vector(p["pitchAxis"]).normalized,
                OfOutfit = Lies(pushes[kind][wears], chairs[kind][wears]["sit"]),
            };
            var swing = p["swing"];
            if (swing.IsObject)
            {
                place._thigh = swing["thigh"][0].Int();
                place._swingAxis = Vector(swing["axis"]).normalized;
                place._share = swing["share"].Float();
                place._shareBack = swing["shareBack"].Exists ? swing["shareBack"].Float() : place._share;
                place._thighRest = file["thighRest"][place._thigh.ToString(System.Globalization.CultureInfo.InvariantCulture)].Float();
            }
            return place;
        }

        static Vector3 Vector(JsonValue v)
        {
            if (v.Count != 3) throw new FormatException("a worn place lacks a vector");
            return new Vector3(v[0].Float(), v[1].Float(), v[2].Float());
        }

        static Quaternion Turn(JsonValue q)
        {
            if (q.Count != 4) throw new FormatException("a worn place lacks its turn");
            return new Quaternion(q[0].Float(), q[1].Float(), q[2].Float(), q[3].Float()).normalized;
        }

        /// <summary>Position and turn of the weapon's own origin in the figure's space (before its root is mirrored).</summary>
        /// <param name="bone">the turn of <see cref="Bone"/> in that space</param>
        /// <param name="forward">the chest's level forward line there</param>
        /// <param name="clip">what the body does</param>
        public void Lay(Transform root, IReadOnlyList<Transform> bones, Quaternion bone, Vector3 forward, Lie lie, string clip, out Vector3 at, out Quaternion turn)
        {
            var p = _position + _outward * lie.Push;
            var rotation = _rotation;
            var about = p + rotation * _tip * _pivot;
            if (lie.Slant != 0f)
            {
                rotation *= Quaternion.AngleAxis(lie.Slant, Vector3.up); // the edge side is up at the hip
                p = about - rotation * _tip * _pivot;
            }
            var pitch = Quaternion.AngleAxis(lie.Pitch, _pitchAxis);
            p = about + pitch * (p - about);
            at = root.InverseTransformPoint(bones[Bone].position) + bone * p;
            turn = bone * (pitch * rotation);
            if (_thigh <= 0 || Sitting(clip)) return;
            var way = root.InverseTransformPoint(bones[_thigh + 1].position) - root.InverseTransformPoint(bones[_thigh].position);
            float swing = Mathf.Clamp(Mathf.Atan2(Vector3.Dot(way, forward), -way.y) - _thighRest, -Widest, Widest);
            swing *= swing < 0f ? _shareBack : _share;
            about = root.InverseTransformPoint(bones[Bone].position) + bone * about;
            var by = Quaternion.AngleAxis(swing * Mathf.Rad2Deg, bone * _swingAxis);
            at = about + by * (at - about);
            turn = by * turn;
        }
    }
}
