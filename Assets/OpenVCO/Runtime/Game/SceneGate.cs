using OpenVCO.Client;
using OpenVCO.Net;

namespace OpenVCO.Game
{
    /// <summary>
    /// The one "the new scene is up" signal for the automatic drivers (Find NPC, Codex / Voyage Log journeys, Auto
    /// Navigate, auto path, the autopilot scripts) and the NPC menu: true only when the world on screen is the scene the
    /// server has the player in. The server's EnterScene changes GameClient.World at once (scene id, the new NPCs, the own
    /// position), long before the scene is built; a driver ticked in that window walked up to the NPC under the loading
    /// picture and opened his dialogue there (Find NPC to Verne from Athens Port). WorldController.Loading stays set until
    /// the own character / ship and the actors in view have their models, the shore water is built and two frames have been
    /// drawn (WaitForActors), and GameUi drops the loading screen on the same test (GameUi.WantedScreen).
    /// </summary>
    public static class SceneGate
    {
        /// <summary>The scene the server has the client in is loaded and shown (the loading screen is gone).</summary>
        public static bool Shown(GameClient c)
        {
            var wc = WorldController.Instance;
            return c != null && c.World.InScene && c.World.SceneId != 0 && wc != null && !wc.Loading && wc.LoadedScene == c.World.SceneId;
        }

        public static bool Shown() => Shown(NetSession.Instance != null ? NetSession.Instance.Client : null);

        /// <summary>The player-facing line for an order given while the scene still loads.</summary>
        public const string WaitText = "Wait until the scene has loaded.";
    }
}
