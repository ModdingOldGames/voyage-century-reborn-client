using OpenVCO.Client.World;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Drawn motion of a ship. The sums are in the shared library, where the server's tests measure them (OpenVCO.Client.World
    /// ShipTrack, ShipHelm and ChartHelm; vco-server-emulator docs/sea-and-sky.md "Ship inertia"): a full-size ship follows the
    /// server's track with a rudder that bites slowly and a rate of turn that builds up and dies away; a toy ship on the world
    /// map stands exactly where the server has her and only her bow comes round softly.
    /// </summary>
    public sealed class ShipMotion
    {
        readonly ShipHelm _helm = new ShipHelm();
        readonly ChartHelm _chart = new ChartHelm();
        bool _onChart;

        public Vector3 Position;
        public float Yaw;
        public float Speed;
        /// <summary>Heel angle in degrees (positive = heeled to port, Unity roll).</summary>
        public float Heel;
        public float YawRate;
        public bool IsSet { get; private set; }

        /// <summary>Length of the hull (m): the longer, the slower she answers the helm.</summary>
        public void SetLength(float metres) => _helm.SetLength(metres);

        /// <summary>A full-size ship at the client's time.</summary>
        public void Sail(ShipTrack track, float height, bool snap, double now)
        {
            if (snap || !IsSet || _onChart) _helm.Snap(track, now);
            else _helm.Advance(track, now);
            _onChart = false;
            IsSet = true;
            Position = new Vector3(_helm.X, height, _helm.Z);
            Yaw = _helm.Yaw;
            YawRate = _helm.Rate;
            Speed = _helm.Way;
            Heel = _helm.Heel;
        }

        /// <summary>A toy ship of the world map: the server's place, the bow brought round to yaw.</summary>
        public void Chart(Vector3 server, float yaw, float speed, bool snap, double now)
        {
            if (snap || !IsSet || !_onChart) _chart.Snap(yaw, now);
            else _chart.Advance(yaw, now);
            _onChart = true;
            IsSet = true;
            Position = server;
            Yaw = _chart.Yaw;
            YawRate = 0f;
            Speed = speed;
            Heel = 0f;
        }
    }
}
