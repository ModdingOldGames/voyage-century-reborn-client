using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Net;
using OpenVCO.UI;
using UnityEngine;

namespace OpenVCO.Game
{
    /// <summary>
    /// The arrow keys at sea (OpenVCO, high seas and offshore): left and right hold the helm over as long as they are down, up and
    /// down set the sails a step higher or lower. The client only says which way the helm lies ("Helm -1 / 0 / 1", again twice
    /// a second while it is held); how fast she turns is the server's affair. At anchor she turns where she lies, and no key
    /// weighs the anchor. Shift + arrows move the camera, as the arrows alone do on land.
    /// </summary>
    public sealed class ShipKeys : MonoBehaviour
    {
        const float Again = 0.5f, SailFirst = 0.45f, SailNext = 0.25f;
        static int _sent;
        float _nextWord, _nextSail;
        /// <summary>QA: the helm held by the bridge (AgentBridge "helm").</summary>
        public static int Held;

        static GameClient Client => NetSession.Instance != null ? NetSession.Instance.Client : null;

        /// <summary>The captain stands on a ship and the scene is shown: the arrows are hers, not the camera's.</summary>
        public static bool Aboard => AutoNavigator.AtSea(Client) && SceneGate.Shown(Client);

        void Update()
        {
            var c = Client;
            int side = 0;
            if (c != null && Aboard)
            {
                var kb = VcoInput.Keys;
                if (kb != null && !VcoUi.Typing && !UiPanel.AnyArrows() && !NpcDialogPanel.TakesArrows && !VcoInput.Shift(kb) && !VcoInput.Ctrl(kb) && !VcoInput.Alt(kb))
                {
                    side = (kb.rightArrowKey.isPressed ? 1 : 0) - (kb.leftArrowKey.isPressed ? 1 : 0);
                    Sails((kb.upArrowKey.isPressed ? 1 : 0) - (kb.downArrowKey.isPressed ? 1 : 0), kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame);
                }
                if (side == 0) side = Held;
            }
            if (c == null) { _sent = 0; return; }
            if (side == 0)
            {
                if (_sent != 0) c.Command("Helm 0");
                _sent = 0;
                return;
            }
            if (side == _sent && Time.unscaledTime < _nextWord) return;
            if (_sent == 0) WorldController.Instance?.TakeHelm();
            _sent = side;
            _nextWord = Time.unscaledTime + Again;
            c.Command("Helm " + side);
        }

        void Sails(int step, bool pressed)
        {
            if (step == 0 || !pressed && Time.unscaledTime < _nextSail) return;
            _nextSail = Time.unscaledTime + (pressed ? SailFirst : SailNext);
            (GameUi.Instance != null ? GameUi.Instance.Screen as HudScreen : null)?.SailStep(step);
        }
    }
}
