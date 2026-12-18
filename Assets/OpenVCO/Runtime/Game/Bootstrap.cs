using OpenVCO.CameraRig;
using UnityEngine;

namespace OpenVCO.Game
{
    /// <summary>Creates the client's root objects in whatever scene starts first.</summary>
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (ShipAudit.Requested)
            {
                new GameObject("Ship model audit").AddComponent<ShipAudit>();
                return;
            }
            if (MonsterAudit.Requested)
            {
                new GameObject("Monster model audit").AddComponent<MonsterAudit>();
                return;
            }
            if (PortShipSweep.Requested)
            {
                new GameObject("Port ship berth sweep").AddComponent<PortShipSweep>();
                return;
            }
            if (ItemCapture.Requested)
            {
                new GameObject("Handbook item capture").AddComponent<ItemCapture>();
                return;
            }
            if (Object.FindAnyObjectByType<GameFlow>() != null) return;
            var go = new GameObject("[OpenVCO]");
            Object.DontDestroyOnLoad(go);
            var flow = go.AddComponent<GameFlow>();
            go.AddComponent<WorldController>();
            OpenVCO.UI.GameUi.Ensure(flow);
            OpenVCO.Audio.VcoAudio.Ensure(); // front-end music (1025_1.ogg) and UI sounds
            WorldController.PointerOverUi = () => OpenVCO.UI.VcoUi.PointerOverUi || GameFlow.DevGui;
            var cam = Camera.main;
            if (cam == null) { cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>(); }
            cam.farClipPlane = 3000f;
            if (cam.GetComponent<OrbitCamera>() == null) cam.gameObject.AddComponent<OrbitCamera>();
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 150f;
            RenderSettings.fogEndDistance = 900f;
            RenderSettings.fogColor = new Color(0.62f, 0.7f, 0.78f);
        }
    }
}
