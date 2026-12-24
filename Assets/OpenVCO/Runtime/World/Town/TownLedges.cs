using System.Collections.Generic;
using OpenVCO.Formats.Actors;
using UnityEngine;
using Random = UnityEngine.Random;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// Sitting on the town's own edges (server docs/city-life.md "Ledges and pier edges"): the legs over a quay or terrace, sitting down
    /// and getting up as movements of their own (LedgePoses, OpenVCO.Formats). Townsfolk, children by day, and players.
    /// </summary>
    public sealed partial class TownLife
    {
        sealed partial class Seat
        {
            /// <summary>A ledge (legs over the edge) or a low wall, not a piece of furniture.</summary>
            public bool Edge => Ledge || Kind == "wall" || Kind == "wall-c";
            public bool Ledge => Kind != null && Kind.StartsWith("ledge", System.StringComparison.Ordinal);
            /// <summary>To which side one turns to sit down over the edge.</summary>
            public float Way => Kind.StartsWith("ledge-l", System.StringComparison.Ordinal) ? -1f : 1f;
            /// <summary>Low, or over water: fit for children.</summary>
            public bool ForChildren => Kind == "wall-c" || Kind == "ledge-lc" || Kind == "ledge-rc";
            /// <summary>Out of doors, where nobody sits in the rain.</summary>
            public bool Outside => Prop >= 0 || Edge;
        }

        sealed partial class Sitter
        {
            public bool Measured, Child, Player;
            public PoseRig Rig;
            public LedgePoses.Body Body;
            public ActorAnimator RigOf;
            public float Tempo = 1f, Skirt, Seated = -1f, UpFrom, Seed;
            /// <summary>The pose of the last frame, and the one the movement goes on from after a change of mind.</summary>
            public Quaternion[] Last, Was; public Vector3 LastHips, WasHips, LastRoot, WasRoot; public Quaternion LastTurn, WasTurn;
        }

        /// <summary>How much of the way a foot takes to come from the last pose into getting up (s).</summary>
        const float LedgeBlend = .32f;
        /// <summary>A player is up again after this long at most; the server holds his first step as long (ClientSession.LeaveSeat).</summary>
        const float PlayerUpSeconds = 1.9f;

        static float LedgeUpSeconds(Sitter s) => s.Player ? PlayerUpSeconds : LedgePoses.UpSeconds / s.Tempo;
        static float LedgeExit(Sitter s) => LedgeUpSeconds(s) * (1f - s.UpFrom);

        void PrepareLedge(Sitter s, Folk f)
        {
            if (!s.Seat.Ledge) return;
            s.Child = f != null && f.Role == Role.Child; s.Player = f == null;
            s.Seed = f != null ? f.Id * 2.37f : 0f;
            // nobody quite like the next one, children quicker
            s.Tempo = s.Player ? 1.3f : (s.Child ? 1.42f : 1f) * Random.Range(.84f, 1.16f);
            // a moment on the brink first, no two alike: couples and friends do not sit down in step
            if (f != null) s.Since += Random.Range(0f, Mate(s.Seat) != null ? 1.1f : .4f);
            s.Skirt = f == null ? 1f : f.Woman || !s.Child && f.Model / 1000 != 3201 ? 1f : 0f;
        }

        void RiseFromLedge(Sitter s)
        {
            float t = (Time.time - s.Since) / (LedgePoses.DownSeconds / s.Tempo);
            // half way down one gets up from where one is
            s.UpFrom = t >= 1f ? 0f : t > .55f ? Mathf.Lerp(.47f, 0f, (t - .55f) / .45f) : t > .26f ? Mathf.Lerp(.78f, .5f, (t - .26f) / .29f) : .8f;
            if (s.Last == null) return;
            s.Was = (Quaternion[])s.Last.Clone(); s.WasHips = s.LastHips; s.WasRoot = s.LastRoot; s.WasTurn = s.LastTurn;
        }

        static float Unwrap(float yaw, float near) => near + Mathf.DeltaAngle(near, yaw);

        void PoseLedge(Sitter s, Transform root, ActorAnimator a, Matrix4x4[] bind, Vector3 exit, Quaternion facing, Folk f)
        {
            var bones = a.Bones;
            if (bones == null || bones.Count != 26) return;
            var seat = s.Seat;
            float now = Time.time;
            a.SetHandsFree(true);
            a.Overlay("standing0", now, 1f);
            if (s.Rig == null || s.RigOf != a) { s.Rig = new PoseRig(root, a, bind); s.RigOf = a; s.Measured = false; s.Last = null; } // another outfit brings another body
            if (!s.Rig.Ok) return;
            s.Rig.Reset();
            if (!s.Measured) { s.Body = LedgePoses.Body.Of(s.Rig); s.Measured = true; }

            var rot = Quaternion.Euler(0f, seat.Yaw, 0f);
            bool up = s.Left >= 0f;
            float t = up ? Mathf.Clamp01(s.UpFrom + (now - s.Left) / LedgeUpSeconds(s)) : Mathf.Clamp01((now - s.Since) / (LedgePoses.DownSeconds / s.Tempo));
            s.Depth = up ? 0f : t >= 1f ? 1f : t * .9f;
            if (t >= 1f && !up && s.Seated < 0f) s.Seated = now;
            float turned = 82f * seat.Way, size = Mathf.Max(.1f, root.localScale.y);
            var stand = new Vector3(seat.Stand.x, seat.Pos.y, seat.Stand.y);
            Vector3 edge(Vector3 v) { v = Quaternion.Inverse(rot) * (v - seat.Pos) / size; v.y = 0f; return v; }
            var p = new LedgePoses.Pose { Up = up, T = t, Time = now + s.Seed, Way = seat.Way, Skirt = s.Skirt };
            if (!up) { p.From = PoseRig.N(edge(s.From)); p.FromYaw = Unwrap(s.Facing.eulerAngles.y - seat.Yaw, turned); }
            else { p.From = PoseRig.N(edge(stand)); p.FromYaw = seat.Way * 138f; }
            if (!up && s.Seated >= 0f) Idle(s, ref p, now - s.Seated, f);

            var (hips, yaw) = LedgePoses.Hips(s.Body, p);
            root.SetPositionAndRotation(seat.Pos + rot * new Vector3(hips.X, 0f, hips.Z) * size, Quaternion.Euler(0f, seat.Yaw + yaw, 0f));
            LedgePoses.Apply(s.Rig, p, s.Body);
            if (up)
            {
                float into = Ease(0f, LedgeBlend, now - s.Left);
                if (s.Was != null && into < 1f)
                {
                    root.SetPositionAndRotation(Vector3.Lerp(s.WasRoot, root.position, into), Quaternion.Slerp(s.WasTurn, root.rotation, into));
                    for (int i = 0; i < bones.Count; i++) bones[i].localRotation = Quaternion.Slerp(s.Was[i], bones[i].localRotation, into);
                    bones[0].localPosition = Vector3.Lerp(s.WasHips, bones[0].localPosition, into);
                }
                // the last step ends where the server has him
                float leave = Ease(.86f, 1f, t);
                if (s.Player && leave > 0f) root.SetPositionAndRotation(Vector3.Lerp(root.position, exit, leave), Quaternion.Slerp(root.rotation, facing, leave));
            }
            s.Last ??= new Quaternion[bones.Count];
            for (int i = 0; i < bones.Count; i++) s.Last[i] = bones[i].localRotation;
            s.LastHips = bones[0].localPosition; s.LastRoot = root.position; s.LastTurn = root.rotation;
        }

        /// <summary>Children swing their legs, grown-ups seldom and slowly; looks: LooksAt.</summary>
        void Idle(Sitter s, ref LedgePoses.Pose p, float since, Folk f)
        {
            float into = Ease(0f, 1.1f, since), time = p.Time;
            if (s.Child)
            {
                p.Beat = 3.1f + .9f * Mathf.Abs(Mathf.Sin(s.Seed));
                p.Swing = into * Mathf.Lerp(.25f, 1.25f, Mathf.SmoothStep(0f, 1f, .5f + .9f * Mathf.Sin(time * .31f)));
            }
            else p.Swing = into * .55f * Mathf.SmoothStep(0f, 1f, 2.4f * Mathf.Sin(time * .19f) - 1.1f);
            if (f != null && f.Gesture != null) return;
            // the head: mostly out over the water, often to the neighbour, seldom down at the feet
            float beat = time * (s.Child ? .21f : .13f), at = Mathf.Floor(beat), turn = Mathf.SmoothStep(0f, 1f, (beat - at) * (s.Child ? 9f : 7f));
            float side = float.NaN;
            if (f != null && Mate(s.Seat) is Folk mate && mate.Root) side = Mathf.Clamp(Mathf.DeltaAngle(s.Seat.Yaw, Mathf.Atan2(mate.P.x - f.P.x, mate.P.y - f.P.y) * Mathf.Rad2Deg), -58f, 58f);
            var look = into * Vector2.Lerp(LooksAt(at - 1f, s.Seed, side), LooksAt(at, s.Seed, side), turn);
            p.LookRight = look.x; p.LookDown = look.y;
        }

        /// <summary>One look of a seated person: degrees to the right, and down.</summary>
        static Vector2 LooksAt(float nth, float seed, float neighbour)
        {
            float a = Mathf.Repeat(Mathf.Sin(nth * 12.9898f + seed * 78.233f) * 43758.547f, 1f), b = Mathf.Repeat(a * 97.31f, 1f) * 2f - 1f;
            if (a < .36f) return new Vector2(float.IsNaN(neighbour) ? 38f * b : neighbour, 1f + 2f * b);
            if (a < .46f) return new Vector2(12f * b, 22f);
            return new Vector2(20f * b, 2f * b);
        }

        sealed partial class Folk { public Seat OffEdge; }

        /// <summary>Whoever got up from the edge walks off it, instead of standing with the toes over the water.</summary>
        bool LeavesEdge(Folk f)
        {
            var seat = f.OffEdge;
            f.OffEdge = null;
            if (seat == null || f.GoHome || f.Shelter.HasValue || f.Leader != null) return false;
            float a = seat.Yaw * Mathf.Deg2Rad;
            return Go(f, Near(seat.Stand - new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * 6f, 0f, 3.5f), null);
        }

        /// <summary>Two children come down to a harbour that has a place at the water for them.</summary>
        bool PlacesForChildren { get { foreach (var s in _seats) if (s.Edge && s.ForChildren) return true; return false; } }

        // ---- who sits there -------------------------------------------------------------------------------------------------------

        /// <summary>By day and in dry weather only; nobody starts when rain is close.</summary>
        static bool EdgeWeather => !Night && Sunny;

        bool EdgeFits(Folk f, Seat s) => EdgeWeather && (f.Role == Role.Child ? s.ForChildren : !s.Ledge || f.Parasol == null && f.Lantern == null && !f.Tool && !Carrying(f));

        /// <summary>A child tired of running sits down on a low wall or over the water for a while, best beside another one.</summary>
        bool ChildSits(Folk f)
        {
            if (Time.time < f.NextSit || !EdgeWeather || !TownDay.ChildrenOut(Hour + .3f) || Random.value > (_place == "dock" ? .5f : .22f)) return false;
            int there = 0;
            foreach (var o in _folk) if (o.Role == Role.Child && o.Seat != null) there++;
            if (there > 1) return false;
            var free = new List<Seat>();
            foreach (var s in _seats)
                if (s.Edge && s.ForChildren && !s.Held && s.By == null && !RealNear(XZ(s.Pos), .6f) && (XZ(s.Pos) - f.P).sqrMagnitude < 45f * 45f && !InWild(XZ(s.Pos)) && PoseFits(f, s))
                {
                    if (Mate(s)?.Role == Role.Child) { free.Clear(); free.Add(s); break; }
                    free.Add(s);
                }
            return free.Count > 0 && GoSit(f, free[Random.Range(0, free.Count)]);
        }
    }
}
