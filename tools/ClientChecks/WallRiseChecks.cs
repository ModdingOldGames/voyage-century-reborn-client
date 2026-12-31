using System;
using System.Numerics;
using OpenVCO.CameraRig;

namespace OpenVCO.ClientChecks
{
    /// <summary>The camera in mazes: a corridor with a wall behind the player, a ceiling or none.</summary>
    static class WallRiseChecks
    {
        /// <summary>Free length at a pitch with a wall so far behind the focus (up to its top edge) and a ceiling so far above it.</summary>
        static Func<float, float, float> Corridor(float wall, float wallTop, float ceiling) => (pitch, length) =>
        {
            double up = Math.Sin(pitch * Math.PI / 180), back = Math.Cos(pitch * Math.PI / 180), free = length;
            if (back > 1e-6 && wall / back * up < wallTop) free = Math.Min(free, wall / back);
            if (up > 1e-6) free = Math.Min(free, ceiling / up);
            return (float)free;
        };

        public static void Run(Action<bool, string> check)
        {
            check(WallRise.Wanted(Corridor(100, 100, 100), 30, 14) == 0, "maze camera: no wall, no rise");
            float open = WallRise.Wanted(Corridor(3, 6, 1000), 30, 14);
            check(open > 0 && Corridor(3, 6, 1000)(30 + open, 14) >= 13.7f && Corridor(3, 6, 1000)(30, 14) < 4, "maze camera: a wall 3 m behind and an open top: 14 m instead of under 4");
            check(WallRise.Wanted(Corridor(3, 100, 3.2f), 30, 14) == 0, "maze camera: a low ceiling, nothing to win, no rise");
            // Crete -121.3 / 86.9: the back to the wall, the captain filled the picture from 0.5 m
            foreach (float pitch in new[] { 10f, 20f, 30f, 45f, 60f })
            {
                var back = Corridor(0.4f, 12, 1000);
                float up = WallRise.Wanted(back, pitch, 14);
                check(back(pitch + up, 14) >= 4f && pitch + up <= WallRise.Steepest, "maze camera: the back to the wall at pitch " + pitch + ": " + back(pitch + up, 14).ToString("0.0") + " m");
            }
            // what the camera really does there: the sphere of 0.3 m chooses the view, the wider one (0.4 m more) holds it back.
            // One that touches the wall from the start does not see it.
            foreach (float wallAt in new[] { 0.5f, 0.6f, 0.69f, 0.72f, 0.75f, 0.9f, 1.2f, 2f })
            {
                Func<float, float, float> Sphere(float radius) => (p, l) => radius >= wallAt ? l : Math.Max(0.45f, Corridor(wallAt - radius, 16, 16)(p, l));
                float view = 19f + WallRise.Wanted(Sphere(0.3f), 19f, 7f);
                float held = Math.Min(Sphere(0.3f)(view, 7f), Sphere(0.3f + 0.4f * WallRise.SoftShare(view - 19f, view))(view, 7f));
                check(held >= 4f, "maze camera: a wall " + wallAt + " m behind the captain (roof 18 m): the view ends " + held.ToString("0.0") + " m away");
            }
            check(WallRise.SoftShare(0f, 80f) == 1f, "maze camera: without a rise the camera glides towards walls as before");
            check(WallRise.Wanted(Corridor(0.4f, 100, 0.9f), 30, 14) == 0 && WallRise.CaptainFade(0.5f) >= 0.89f && WallRise.CaptainFade(1.5f) == 0f,
                "maze camera: the back to the wall under a low ceiling: no rise, the captain fades");
            // Mallorca -145 / 293: the face leans over the captain and passes 1 cm in front of his chest
            var knee = new Vector3(0, 0.4f, 0);
            var chest = new Vector3(0, 1.6f, 0);
            FreeFocus.Hit Rock(Vector3 on, Vector3 face, bool roof) => (Vector3 from, Vector3 to, out Vector3 point, out Vector3 normal) =>
            {
                point = normal = Vector3.Zero;
                float best = 2f;
                foreach (var (p, n) in roof ? new[] { (on, face), (new Vector3(0, 1.2f, 0), -Vector3.UnitY) } : new[] { (on, face) })
                {
                    float a = Vector3.Dot(from - p, n), b = Vector3.Dot(to - p, n);
                    if (a <= 0f || b > 0f || a / (a - b) >= best) continue;
                    best = a / (a - b);
                    point = from + (to - from) * best;
                    normal = n;
                }
                return best < 2f;
            };
            var leaning = Vector3.Normalize(new Vector3(0.9f, -0.44f, -0.06f));
            var cave = Rock(chest + new Vector3(0.01f, 0, 0), leaning, false);
            Vector3 moved = FreeFocus.Shift(cave, knee, chest, Vector3.Zero, FreeFocus.Room);
            float off = Vector3.Dot(chest + moved - (chest + new Vector3(0.01f, 0, 0)), leaning);
            check(cave(knee, chest, out _, out _) && !cave(knee, chest + moved, out _, out _) && Math.Abs(off - FreeFocus.Room) < 0.01f && moved.Length() < 0.7f,
                "cave camera: rock leaning over the captain: the camera turns about a point " + off.ToString("0.00") + " m in front of it, " + moved.Length().ToString("0.00") + " m aside");
            Vector3 least = FreeFocus.Shift(cave, knee, chest, Vector3.Zero, FreeFocus.Least);
            check(!cave(knee, chest + least, out _, out _) && least.Length() < 0.1f, "cave camera: one step into it moves the point by " + least.Length().ToString("0.00") + " m only, no jump");
            check(FreeFocus.Shift(Rock(new Vector3(-2, 0, 0), Vector3.UnitX, false), knee, chest, Vector3.Zero, FreeFocus.Room) == Vector3.Zero, "cave camera: a wall beside the captain moves nothing");
            Vector3 low = FreeFocus.Shift(Rock(new Vector3(-9, 0, 0), Vector3.UnitX, true), knee, chest, Vector3.Zero, FreeFocus.Room);
            check(chest.Y + low.Y < 1.2f && chest.Y + low.Y > 0.4f, "cave camera: under a low roof the point stays below it (" + (chest.Y + low.Y).ToString("0.00") + " m)");
            var rise = new WallRise();
            var wall = Corridor(3, 6, 1000);
            float t = 0;
            for (; t < 0.1f; t += 0.016f) rise.Tick(true, wall, 30, 14, t);
            check(rise.To == 0, "maze camera: a pillar passed in a tenth of a second does nothing");
            // the wall comes and goes nearer all the time: the wish changes with every frame
            var winding = new WallRise();
            int moves = 0;
            float before = 0;
            for (t = 0; t < 3f; t += 0.016f)
            {
                float near = 2.5f + 1.5f * (float)Math.Sin(t * 9);
                winding.Tick(true, Corridor(near, 6, 1000), 30, 14, t);
                if (winding.To != before) { moves++; before = winding.To; }
            }
            check(winding.To > 0 && moves <= 4, "maze camera: rises on a winding way too, and stays calm (" + moves + " changes in 3 s)");
            for (; t < 3.5f; t += 0.016f) winding.Tick(true, Corridor(100, 100, 100), 30, 14, t);
            check(winding.To > 0, "maze camera: stays up for a moment in the open");
            for (; t < 5f; t += 0.016f) winding.Tick(true, Corridor(100, 100, 100), 30, 14, t);
            check(winding.To == 0, "maze camera: and comes down again");
        }
    }
}
