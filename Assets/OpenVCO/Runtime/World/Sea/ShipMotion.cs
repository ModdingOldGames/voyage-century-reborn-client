using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Drawn motion of a ship (full-size hulls and the world-map toy ships) after the original client (GameProj.dll, see
    /// vco-server-emulator docs/original-client-reference.md "Ship movement"): the bow swings at the server's rate of turn
    /// (the 0x2a TURN, tenths of a degree per second), the ship always moves along her bow (no sideways sliding), and the
    /// server's manoeuvres (chains of short chords along arcs, gathering and losing way) are followed by steering at a point
    /// a little ahead on the server's track (pure pursuit) and by trimming the speed along it, so the drawn hull stays on
    /// the track without ever being pushed sideways. Heel: the original heels the hull by the TURN sign up to 0.15 rad,
    /// building at 0.1 rad/s and righting at 0.2 rad/s; the TURN sign is the side the bow swings to, and the hull heels
    /// outward (a starboard turn lists her to port: original 0.70 client at sea, Athens Offshore capture h1).
    /// </summary>
    public sealed class ShipMotion
    {
        public Vector3 Position;
        public float Yaw;
        public float Speed;
        /// <summary>Heel angle in degrees (positive = heeled to port, Unity roll), eased like the original.</summary>
        public float Heel;
        public float YawRate;
        bool _set;

        /// <summary>Original client heel limit (0.15 rad) and its build / righting rates (0.1 / 0.2 rad/s), in degrees.</summary>
        public const float HeelMax = 8.6f, HeelBuild = 5.7f, HeelRight = 11.5f;

        public bool IsSet => _set;

        public void Snap(Vector3 position, float yaw, float speed = 0f)
        {
            Position = position; Yaw = yaw; Speed = speed; YawRate = 0f; _set = true;
        }

        /// <param name="server">server position now (dead reckoning of the current leg)</param>
        /// <param name="course">direction of the current leg (unit, y = 0) or zero when stopped</param>
        /// <param name="serverSpeed">speed of the current leg (0 when arrived)</param>
        /// <param name="turnRate">degrees per second the bow may swing (the last non-zero |TURN| / 10)</param>
        /// <param name="restYaw">heading to settle on once stopped (the leg's end heading)</param>
        /// <param name="scale">1 for port-scale ships, ~1/22 for the world-map toys (look-ahead and tolerances shrink)</param>
        /// <param name="maxDeviation">furthest the drawn hull may be from the server track before it is pulled over</param>
        public void Step(Vector3 server, Vector3 course, float serverSpeed, float turnRate, float restYaw, float scale, float maxDeviation, float dt)
        {
            if (!_set) Snap(server, restYaw);
            var err = server - Position; err.y = 0;
            bool underway = serverSpeed > 0.01f && course.sqrMagnitude > 0.5f;
            float rate = Mathf.Max(turnRate, 6f);

            // where to point the bow: a point ahead on the server track (pure pursuit), or the rest heading once there
            float wantYaw = Yaw;
            if (underway)
            {
                // half a second ahead (time, not lengths: the world map sails at port speeds over a 1/22 scale map)
                float look = Mathf.Max(serverSpeed * 0.5f, 1.2f * scale);
                var aim = server + course * look - Position; aim.y = 0;
                if (aim.sqrMagnitude > 1e-6f) wantYaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            }
            else if (err.magnitude > 0.3f * scale)
            {
                // short of the stop point: keep the bow on it while gliding in (never back up)
                float toward = Mathf.Atan2(err.x, err.z) * Mathf.Rad2Deg;
                wantYaw = Mathf.Abs(Mathf.DeltaAngle(Yaw, toward)) < 100f ? toward : restYaw;
            }
            else wantYaw = restYaw;
            float before = Yaw;
            // a little faster than the server's rate, so the drawn bow catches up after a lag (a pursuit lags by design)
            Yaw = Mathf.MoveTowardsAngle(Yaw, wantYaw, rate * 1.25f * dt);
            YawRate = Mathf.DeltaAngle(before, Yaw) / Mathf.Max(dt, 1e-4f);

            // speed along the bow: the server's, trimmed by how far ahead / behind the track the drawn hull is
            var fwd = new Vector3(Mathf.Sin(Yaw * Mathf.Deg2Rad), 0, Mathf.Cos(Yaw * Mathf.Deg2Rad));
            float along = Vector3.Dot(err, fwd);
            float target;
            if (underway) target = Mathf.Clamp(serverSpeed + along * 1.5f, serverSpeed * 0.3f, serverSpeed * 1.6f + 0.5f * scale);
            else target = along > 0.05f * scale ? Mathf.Min(along * 1.2f, Mathf.Max(Speed, 1.5f * scale)) : 0f;
            // the bow off the course: she makes less way (a ship turning hard slows)
            if (underway) target *= Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(Vector3.Dot(fwd, course) * 0.5f + 0.5f));
            Speed = Mathf.MoveTowards(Speed, target, Mathf.Max(3f * scale, Mathf.Abs(target - Speed) * 5f) * dt);
            // past the point where the server ship has stopped: stop (the original client stops dead at a leg's end too)
            if (!underway && along <= 0f) Speed = 0f;
            Position += fwd * (Speed * dt);
            Position.y = server.y;

            // never further off the server track than the sea clearance (or a fraction of a toy length on the world map)
            var off = Position - server; off.y = 0;
            if (off.magnitude > maxDeviation) Position = server + off.normalized * maxDeviation;

            // heel outward of the swing like the original (0.15 rad at most, after ~1.5 s of turning), right again after;
            // Unity roll + = port side down, so a starboard swing (yaw increasing) gives +
            float heelTarget = Mathf.Abs(YawRate) > 1.5f && (underway || Speed > 0.2f * scale) ? Mathf.Sign(YawRate) * HeelMax : 0f;
            bool building = heelTarget != 0f && Mathf.Sign(heelTarget) == Mathf.Sign(Heel == 0f ? heelTarget : Heel) && Mathf.Abs(heelTarget) > Mathf.Abs(Heel);
            Heel = Mathf.MoveTowards(Heel, heelTarget, (building ? HeelBuild : HeelRight) * dt);
        }
    }
}
