using System;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>A pack animal walks behind its owner (World/PackTrail).</summary>
    static class PackTrailChecks
    {
        const float Dt = 1f / 60f;

        static float Apart(PackTrail t, float x, float z) => (float)Math.Sqrt((t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z));

        public static void Run(Action<bool, string> check)
        {
            PackTrail.Room open = (float x, ref float y, float z) => true;
            foreach (float pace in new[] { 1.8f, 5f, 8f })
            {
                var t = new PackTrail();
                float z = 0f, most = 0f, jump = 0f, near = float.MaxValue;
                t.Step(0, 0, 0, 0, 1, open, Dt);
                int changes = 0, creeping = 0; bool moving = false;
                for (int i = 0; i < 1200; i++)
                {
                    float px = t.X, pz = t.Z;
                    if (i < 900) z += pace * Dt;
                    t.Step(0, 0, z, 0, 1, open, Dt);
                    jump = Math.Max(jump, Apart(t, px, pz));
                    most = Math.Max(most, Apart(t, 0, z));
                    near = Math.Min(near, Apart(t, 0, z));
                    if (i > 900 && t.Moving && t.Speed < 0.5f) creeping++;
                    if (t.Moving != moving) { moving = t.Moving; changes++; }
                }
                check(!t.Moving && changes == 2, $"at {pace} m/s it sets off once and stops once ({changes} changes)");
                check(creeping < 12, $"at {pace} m/s it does not creep up to its place ({creeping * Dt:0.0} s)");
                check(most < 8f && near > 2.4f, $"at {pace} m/s it stays {near:0.0} to {most:0.0} m behind");
                check(jump < 14f * Dt * 1.2f, $"at {pace} m/s it does not jump ({jump * 100:0} cm in one frame)");
                check(t.X < -1f && t.Z < z - 2.4f, "it stands behind him on the left, away from a pet on the right");
            }
            // round the corner of a house (x > 1 and z < 9.5): it never walks through it
            {
                PackTrail.Room house = (float x, ref float y, float z) => !(x > 1f && z < 9.5f);
                var t = new PackTrail();
                float x = 0f, z = 0f; bool through = false;
                t.Step(x, 0, z, 0, 1, house, Dt);
                for (int i = 0; i < 600; i++)
                {
                    if (z < 10.5f) z += 5f * Dt; else x += 5f * Dt;
                    t.Step(x, 0, z, z < 10.5f ? 0 : 1, z < 10.5f ? 1 : 0, house, Dt);
                    through |= t.X > 1.05f && t.Z < 9.45f;
                }
                check(!through && Apart(t, x, z) < 8f, "it takes his way round the corner of a house");
            }
            // at 400 pictures a second the first step is tiny, and it must set off all the same
            foreach (float dt in new[] { 1f / 400f, 1f / 1000f, 1f / 25f })
            {
                var t = new PackTrail();
                float z = 0f;
                t.Step(0, 0, 0, 0, 1, open, dt);
                for (float time = 0f; time < 4f; time += dt) { z += 4f * dt; t.Step(0, 0, z, 0, 1, open, dt); }
                check(t.Moving && Apart(t, 0, z) < 6f, $"it follows at {1f / dt:0} pictures a second ({Apart(t, 0, z):0.0} m behind)");
            }
            // a lane two metres wide: in line behind him
            {
                PackTrail.Room lane = (float x, ref float y, float z) => Math.Abs(x) < 1f;
                var t = new PackTrail();
                float z = 0f, wide = 0f;
                t.Step(0, 0, 0, 0, 1, lane, Dt);
                for (int i = 0; i < 600; i++) { z += 5f * Dt; t.Step(0, 0, z, 0, 1, lane, Dt); wide = Math.Max(wide, Math.Abs(t.X)); }
                for (int i = 0; i < 200; i++) t.Step(0, 0, z, 0, 1, lane, Dt);
                check(wide < 1f && z - t.Z > 4f && z - t.Z < 5.5f, $"in a narrow lane it walks in line, {z - t.Z:0.0} m behind");
            }
            // he turns back and walks past it: it does not walk his loop to its end
            {
                var t = new PackTrail();
                float z = 0f, back = 0f, near = 9f;
                t.Step(0, 0, 0, 0, 1, open, Dt);
                for (int i = 0; i < 400; i++) { z += 5f * Dt; t.Step(0, 0, z, 0, 1, open, Dt); }
                float top = t.Z;
                for (int i = 0; i < 400; i++) { z -= 5f * Dt; t.Step(0, 0, z, 0, -1, open, Dt); back = Math.Max(back, t.Z - top); near = Math.Min(near, Apart(t, 0, z)); }
                check(near > 1f, $"he passes it at arm's length ({near:0.0} m)");
                check(back < 5f && Apart(t, 0, z) < 8f, $"when he turns back it turns with him (it went {back:0.0} m on)");
            }
            // it lies when he leaves: it stays where it is until it is up, and then catches up along his steps
            {
                var t = new PackTrail();
                float z = 0f, moved = 0f; int wanted = -1;
                t.Step(0, 0, 0, 0, 1, open, Dt);
                float x0 = t.X, z0 = t.Z;
                for (int i = 0; i < 600; i++)
                {
                    z += 4f * Dt;
                    t.Held = wanted < 0 || i < wanted + 54; // up 0.9 s after it wants to go
                    t.Step(0, 0, z, 0, 1, open, Dt);
                    if (wanted < 0 && t.Wants) wanted = i;
                    if (t.Held) moved = Math.Max(moved, Apart(t, x0, z0));
                }
                check(moved == 0f && wanted >= 0 && wanted < 30, $"one that lies is not dragged, and gets up at once when he leaves (after {wanted * Dt:0.0} s)");
                check(t.Moving && Apart(t, 0, z) < 6f, $"on its feet it catches up ({Apart(t, 0, z):0.0} m behind)");
            }
            // set down twelve metres on in the same town
            {
                var t = new PackTrail();
                t.Step(0, 0, 0, 0, 1, open, Dt);
                t.Step(12, 0, 0, 0, 1, open, Dt);
                check(!t.Moving && Apart(t, 12, 0) < 4f, "set down elsewhere in the same place he has it with him");
            }
            // up a stair the height is that of the ground under it, and a teleport is not walked
            {
                PackTrail.Room stair = (float x, ref float y, float z) => { float h = z * 0.5f; if (Math.Abs(h - y) > 0.9f) return false; y = h; return true; };
                var t = new PackTrail();
                float z = 0f; bool off = false;
                t.Step(0, 0, 0, 0, 1, stair, Dt);
                for (int i = 0; i < 400; i++) { z += 4f * Dt; t.Step(0, z * 0.5f, z, 0, 1, stair, Dt); off |= Math.Abs(t.Y - t.Z * 0.5f) > 0.35f; }
                check(!off, "on a stair it stands on the steps");
                t.Step(500, 0, 500, 1, 0, open, Dt);
                check(!t.Moving && Apart(t, 500, 500) < 4f && t.X < 498f, "after a teleport it stands behind him at once");
            }
        }
    }
}
