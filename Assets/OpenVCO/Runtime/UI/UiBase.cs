using OpenVCO.Client;
using OpenVCO.Game;
using OpenVCO.Net;
using UnityEngine;

namespace OpenVCO.UI
{
    /// <summary>A full-screen state of the front-end (login, server select, character select/create, loading, HUD).</summary>
    public abstract class UiScreen
    {
        public GameUi Ui;
        protected GameFlow Flow => Ui.Flow;
        protected GameClient Client => NetSession.Instance != null ? NetSession.Instance.Client : null;
        public abstract void Enter();
        public abstract void Exit();
        public virtual void Tick() { }
    }

    /// <summary>
    /// A game window (inventory, shop, dialogue ...): built on first show from its original definition (or framed in code
    /// when the 1.21 client painted it), hidden rather than destroyed, refreshed from the client's world state.
    /// </summary>
    public abstract class UiPanel
    {
        public GameUi Ui;
        public VcoWindow Window { get; private set; }
        protected GameClient Client => NetSession.Instance != null ? NetSession.Instance.Client : null;
        public bool IsOpen => Window != null && Window.gameObject.activeSelf;

        /// <summary>Creates the window (VcoUi.Open of the original definition, or UiKit.Panel).</summary>
        protected abstract VcoWindow Build();

        public void Show()
        {
            Core.FreezeWatch.Note("show panel", GetType().Name);
            bool fresh = Window == null;
            if (Window == null)
            {
                Window = Build();
                if (Window == null) return;
                Window.CloseRequested += Hide;
            }
            bool was = !fresh && Window.gameObject.activeSelf; // a just-built window starts active
            if (!was && RightSlot && Ui != null)
            {
                // Keep the 0.70 character sheet and its attached inventory together. Other
                // right-side tools still replace one another (including the social tabs).
                foreach (var p in Ui.Panels)
                    if (p != this && p.IsOpen && p.RightSlot && !SharesSlotWith(p)
                        && !(Client070Dialogs.Available && (IsCharacter || p.IsCharacter))) p.Hide();
            }
            Window.gameObject.SetActive(true);
            Window.BringToFront();
            if (!was) Audio.VcoAudio.Ui(OpenSound);
            if (!was || !shownOnce) { shownOnce = true; OnShow(); }
            Refresh();
            if (!was) InvalidateLayout();
        }

        bool shownOnce;

        public void Hide()
        {
            if (Window == null || !Window.gameObject.activeSelf) return;
            Window.gameObject.SetActive(false);
            Audio.VcoAudio.Ui(CloseSound);
            UiTooltip.Hide();
            OnHide();
            InvalidateLayout();
        }

        bool IsCharacter => this is CharacterPanel || this is InventoryPanel;

        void InvalidateLayout()
        {
            if (Ui != null && (RightSlot || this is ShopPanel || this is NpcDialogPanel))
                Ui.LayoutPending = true;
        }

        public void Toggle()
        {
            if (IsOpen) Hide();
            else Show();
        }

        /// <summary>Destroys the window (scene/session change); the next Show rebuilds it.</summary>
        public void Dispose()
        {
            if (Window != null)
            {
                if (Window.gameObject.activeSelf) { OnHide(); InvalidateLayout(); }
                VcoUi.Close(Window.WindowName);
            }
            Window = null;
            shownOnce = false;
        }

        /// <summary>Opens in the original's right-hand window column (Character Property, Command Window, Interact,
        /// Control Panel, Logbook, Ship Property, Booth).</summary>
        public virtual bool RightSlot => false;

        /// <summary>Panels drawn as one original window (Character Property + its bag) keep each other open.</summary>
        protected virtual bool SharesSlotWith(UiPanel other) => false;

        /// <summary>UILogic_Main / wn_3dwnd: SE3003 when an interface pops up, SE3024 when it closes.</summary>
        protected virtual string OpenSound => "SE3003";
        protected virtual string CloseSound => "SE3024";

        /// <summary>
        /// The world object this window belongs to (an NPC's shop / tutor / dock, a player's stall, a trade partner); 0 = none.
        /// While it is open GameUi closes it once the player is out of reach of that object, as the NPC menu does
        /// (NpcDialogPanel.InRange: the NPC's talk distance, 30 units for others; Soldier96 rc6 UI-03).
        /// </summary>
        public int TiedTo { get; protected set; }

        /// <summary>The window closed because the player walked away from <see cref="TiedTo"/> (tell the server, if it needs to know).</summary>
        protected virtual void OnWalkedAway() { }

        /// <summary>Ties the window to the NPC whose menu opened it (the NPC menu's object, when it is within reach: a stale
        /// menu of an NPC elsewhere ties nothing).</summary>
        protected void TieToDialogueNpc()
        {
            var menu = Ui?.Panel<NpcDialogPanel>();
            int npc = menu != null ? menu.NpcId : 0;
            TiedTo = npc != 0 && menu.InRange(npc) ? npc : 0;
        }

        /// <summary>Walked away from the NPC this window belongs to: say Goodbye for the player, so the server also closes
        /// the menu and deletes its shelves / storage views (ClientSession.CloseMenu), as the shop does.</summary>
        protected void ByeToTiedNpc()
        {
            if (TiedTo != 0 && Ui != null && Ui.Panel<NpcDialogPanel>().NpcId == TiedTo) Client?.ChooseOption(TiedTo, OpenVCO.Protocol.DialogueAction.Bye);
        }

        /// <summary>Closes the window when the player is out of reach of the object it belongs to; true when it closed.</summary>
        internal bool CloseIfOutOfReach()
        {
            if (TiedTo == 0 || !IsOpen || Ui == null || Ui.Panel<NpcDialogPanel>().InRange(TiedTo)) return false;
            int was = TiedTo;
            Hide();
            try { OnWalkedAway(); }
            finally { if (TiedTo == was) TiedTo = 0; }
            return true;
        }

        public virtual void Refresh() { }
        public virtual void Tick() { }
        protected virtual void OnShow() { }
        protected virtual void OnHide() { }

        /// <summary>Opens an original window by name, optionally moved (top-left, reference pixels) or centred.</summary>
        protected static VcoWindow OpenXml(string name, float? x = null, float? y = null, bool centre = false)
        {
            var w = VcoUi.Open(name);
            if (w == null) return null;
            var rt = (RectTransform)w.transform;
            if (centre)
            {
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
            }
            else if (x != null && y != null)
            {
                rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
                rt.pivot = new Vector2(0, 1);
                rt.anchoredPosition = new Vector2(x.Value, -y.Value);
            }
            return w;
        }
    }
}
