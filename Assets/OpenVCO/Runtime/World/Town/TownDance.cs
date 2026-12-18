using UnityEngine;

namespace OpenVCO.World.Town
{
    public sealed partial class TownLife
    {
        // Original eight-count figures, inspired by regional social dances.
        // Wrist paths are in shoulder-centre space, in metres. The feet
        // change places on the light beat, then take weight on the accent.
        enum Figure { Chain, Heel, Reel, Arch, Shoulder, Wave, Stamp, Lotus, Fan, Silk, Float, Fold, Island }

        readonly struct Dance
        {
            public readonly Figure Figure;
            public readonly float Rate, Width, Height, Dip, Turn;
            public Dance(Figure figure, float bpm, float width, float height, float dip, float turn)
            {
                Figure = figure; Rate = bpm / 60; Width = width; Height = height; Dip = dip; Turn = turn;
            }
        }

        static Dance Routine(string region)
        {
            switch (region)
            {
                case "mediterranean": return new Dance(Figure.Chain, 108, .115f, .106f, .036f, 16);
                case "atlantic": return new Dance(Figure.Heel, 126, .078f, .137f, .043f, 26);
                case "north": return new Dance(Figure.Reel, 138, .081f, .155f, .055f, 21);
                case "ottoman": return new Dance(Figure.Arch, 88, .096f, .048f, .042f, 32);
                case "maghreb": return new Dance(Figure.Shoulder, 116, .072f, .067f, .064f, 19);
                case "arabia": return new Dance(Figure.Wave, 90, .083f, .044f, .044f, 27);
                case "africa": return new Dance(Figure.Stamp, 112, .128f, .179f, .121f, 23);
                case "india": return new Dance(Figure.Lotus, 112, .094f, .118f, .105f, 29);
                case "southeast": return new Dance(Figure.Fan, 80, .066f, .071f, .049f, 28);
                case "china": return new Dance(Figure.Silk, 96, .109f, .084f, .065f, 38);
                case "korea": return new Dance(Figure.Float, 78, .108f, .096f, .081f, 32);
                case "japan": return new Dance(Figure.Fold, 82, .054f, .039f, .039f, 35);
                default: return new Dance(Figure.Island, 120, .121f, .133f, .057f, 18);
            }
        }

        Vector2? DanceSpot()
        {
            Vector2 centre = _danceFloor.Value;
            Vector2? fallback = null;
            for (int i = 0; i < 32; ++i)
            {
                float a = i * 2.4f;
                var p = centre + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (i * .095f);
                if (!_grid.IsWalkable(p.x, p.y) || NearDoor(p, 1.5f) ||
                    _folk.Exists(g => g.Role == Role.Dancer && (g.P - p).sqrMagnitude < 3.4f)) continue;
                fallback ??= p;
                if (Roomy(p, .93f) && !RealNear(p, 1.16f) && !_seats.Exists(s => (XZ(s.Pos) - p).sqrMagnitude < 1.8f)) return p;
            }
            return fallback ?? Near(centre, 1.5f, 2.8f);
        }

        void StartDance(Folk f)
        {
            f.State = State.Work;
            f.Purpose = "dance";
            f.StartedWork = Time.time;
            f.Until = float.PositiveInfinity;
            // Face the audience. A partner joins on the same downbeat.
            if (_keeper.HasValue && (_keeper.Value - f.P).sqrMagnitude > 1)
            {
                Vector2 to = _keeper.Value - f.P;
                f.Face = Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg;
            }
            Loop(f, "standing0");
        }

        // Separate paths for each hand. A half-phrase changes the lead, so
        // one arm can finish a flourish while the other starts the next.
        static Vector3 Wrist(Figure figure, float side, float count)
        {
            float a = count * Mathf.PI * .25f;
            float sweep = Mathf.Sin(a) * side;
            float open = Mathf.Cos(a * 2);
            float beat = Mathf.Sin(a * 4);
            float turn = Mathf.Cos(a) * side;
            float high = .5f + .5f * sweep;
            float outwards = .5f + .5f * open;
            switch (figure)
            {
                case Figure.Chain: // open, link, lift with a hooked forearm
                    return new Vector3(.49f + .15f * open, .026f + .145f * sweep + .048f * beat, .27f + .10f * turn);
                case Figure.Heel: // palm accent on two and six
                    float close = Mathf.Pow(outwards, 4);
                    return new Vector3(.39f - .346f * close, .04f + .295f * sweep, .203f + .225f * close);
                case Figure.Reel: // one hand at the waist, the other in the air
                    return new Vector3(.273f + .132f * open, -.316f + .703f * high, .225f + .085f * turn);
                case Figure.Arch:
                    return new Vector3(.202f + .257f * outwards, .322f + .172f * sweep + .045f * beat, .24f + .10f * turn);
                case Figure.Shoulder:
                    return new Vector3(.399f + .168f * sweep, .102f + .135f * Mathf.Cos(a * 4) * side, .27f + .10f * open);
                case Figure.Wave:
                    return new Vector3(.392f + .207f * turn, .063f + .27f * sweep, .274f - .134f * turn);
                case Figure.Stamp:
                    return new Vector3(.27f + .197f * outwards, -.146f + .22f * beat * side + .092f * sweep, .386f - .131f * open);
                case Figure.Lotus:
                    float accent = Mathf.SmoothStep(0, 1, .5f + .83f * sweep);
                    return new Vector3(.107f + .492f * accent, .075f + .224f * open, .409f - .221f * accent);
                case Figure.Fan:
                    return new Vector3(.31f + .146f * turn, .146f + .199f * Mathf.Sin(a * 2 + side), .393f - .116f * turn);
                case Figure.Silk: // long diagonal sleeve sweeps
                    return new Vector3(.306f + .281f * turn, .021f + .425f * sweep, .32f - .134f * turn);
                case Figure.Float:
                    return new Vector3(.54f + .12f * open, .022f + .275f * turn + .082f * beat, .241f + .086f * sweep);
                case Figure.Fold:
                    return new Vector3(.236f + .193f * sweep, -.125f + .192f * open, .379f + .085f * turn);
                default:
                    return new Vector3(.436f + .145f * sweep, .146f + .24f * beat + .112f * turn, .274f + .138f * open);
            }
        }

        void PoseDance(Folk f)
        {
            var a = f.A;
            var root = f.Root.transform;
            var bones = a.Bones;
            var r = RigOf(f);
            if (!r.Ok || bones.Count < 16) return;
            var d = Routine(_culture);
            float count = (Time.time - _sceneAt) * d.Rate;
            float b = count * Mathf.PI;
            float sway = -Mathf.Cos(b - .21f);
            float pulse = .5f + .5f * Mathf.Cos(b * 2 - .82f);
            float arc = Mathf.Sin(b * .25f);
            float w = Ease(0, .56f, Time.time - f.StartedWork);
            float lean = d.Figure == Figure.Stamp ? 14 + pulse * 13 : 4 + pulse * 4;
            float twist = d.Turn * Mathf.Sin(b * .25f - .46f);
            float roll = d.Figure == Figure.Shoulder ? 10 * Mathf.Sin(b * 2) : 5 * sway;
            var right = root.right; var front = root.forward;
            var hips = bones[0];
            hips.position += (right * (.097f * sway + .067f * arc) - Vector3.up * (.047f + d.Dip * pulse)
                + front * (.042f * Mathf.Sin(b * .5f))) * w;
            Bend(bones[3], front, w * (d.Figure == Figure.Arch ? 9 : 5) * sway, Vector3.up);
            Posture(f, lean * w, twist * w, -w * (lean + 6 * arc));
            Bend(r.Shoulders, front, w * (roll - 6 * sway), Vector3.up);
            if (bones[15].parent == r.Shoulders)
                Bend(bones[15], Vector3.up, w * 18 * Mathf.Sin(b * .25f + .53f), front);

            for (int i = 0; i < 2; ++i)
            {
                float side = i == 0 ? 1 : -1;
                int leg = i == 0 ? 4 : 8;
                var thigh = bones[leg]; var shin = bones[leg + 1]; var foot = bones[leg + 2]; var toe = bones[leg + 3];
                if (shin.parent == thigh && foot.parent == shin && toe.parent == foot)
                {
                    float clock = Mathf.Repeat(count - i, 4);
                    float up = Ease(.04f, .41f, clock) - Ease(.41f, .8f, clock);
                    float down = Ease(2.04f, 2.41f, clock) - Ease(2.41f, 2.8f, clock);
                    float across = Ease(.04f, .8f, clock) - Ease(2.04f, 2.8f, clock);
                    float stride = d.Figure == Figure.Reel || d.Figure == Figure.Heel ? .246f : .092f;
                    var planted = new Vector3(side * (.132f + d.Width * across),
                        .136f + d.Height * (up + down), -.064f + stride * (across - .5f));
                    var ankle = Vector3.Lerp(foot.position, root.TransformPoint(planted), w);
                    var toes = Vector3.Lerp(toe.position - foot.position, front * .191f + right * (.068f * side)
                        - Vector3.up * (.124f + .052f * down), w);
                    Reach(thigh, shin, foot, ankle, front + right * (.45f * side));
                    Aim(foot, toe.position - foot.position, toes);
                }

                var path = Wrist(d.Figure, side, count);
                var pos = r.Shoulders.position + root.TransformDirection(new Vector3(side * path.x, path.y, path.z));
                var wrist = root.rotation * Quaternion.Euler(-path.y * 102 + Mathf.Cos(b * .5f + side) * 18,
                    side * (path.x * 105 - 30), side * (40 * Mathf.Sin(b * .5f - .7f) - 25));
                Hold(r, i, pos, wrist, right * side - front * .46f - Vector3.up * (.83f + .36f * arc), w);
            }
        }
    }
}
