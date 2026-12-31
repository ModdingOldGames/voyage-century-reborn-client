using OpenVCO.Client;
using OpenVCO.World;
using UnityEngine;

namespace OpenVCO.Audio
{
    /// <summary>Sailing sounds of one ship (soundlist.ini class "voyage", 22..60 m): hull and sail noises while under way
    /// (SE5100 航船声, SE5101 船帆声, SE5097 mast creak), the helm when turning (SE5098), the bow wave (SE5015) and the sails
    /// filling when it starts moving (SE5099); the own ship's sails going up (SE5168 升帆开船) and coming down (SE5169 降帆停船);
    /// a burning loop (SE5095) while it sinks.</summary>
    public sealed class ShipSounds : MonoBehaviour
    {
        public EntityView View;
        float _next, _lastYaw, _lastWay = -10f;
        /// <summary>A ship lies still when she has made no way for so long (s): a gap between two courses is no stop.</summary>
        const float StillAfter = 1f;
        bool _moving;
        AudioSource _burn;

        public static void Attach(EntityView v)
        {
            var s = v.GetComponent<ShipSounds>() ?? v.gameObject.AddComponent<ShipSounds>();
            s.View = v;
            s._lastYaw = v.transform.eulerAngles.y;
        }

        void Update()
        {
            if (View == null || View.Entity == null) return;
            bool moving = View.Entity.IsMoving(GameClient.Now);
            var a = VcoAudio.Ensure();
            if (moving) _lastWay = Time.time;
            else if (_moving && Time.time - _lastWay < StillAfter) moving = true;
            if (moving != _moving)
            {
                if (View.IsSelf) a.Play(moving ? "SE5168" : "SE5169", null, transform);
                else if (moving) a.Play("SE5099", null, transform);
            }
            _moving = moving;
            float yaw = transform.eulerAngles.y;
            float turn = Mathf.Abs(Mathf.DeltaAngle(yaw, _lastYaw));
            _lastYaw = yaw;
            if (moving && turn > 0.15f && Random.value < 0.004f) a.Play("SE5098", null, transform);
            if (moving && Time.time >= _next)
            {
                _next = Time.time + Random.Range(3f, 7f);
                string[] ids = { "SE5100", "SE5101", "SE5015", "SE5097" };
                a.Play(ids[Random.Range(0, ids.Length)], null, transform);
            }
            bool sinking = View.Ship != null && View.Ship.Sinking;
            if (sinking && _burn == null) _burn = a.PlayLoop("SE5095", null, transform);
        }

        void OnDestroy()
        {
            if (_burn != null && VcoAudio.Instance != null) VcoAudio.Instance.StopLoop(_burn);
        }
    }
}
