using System;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Protocol;

namespace OpenVCO.UI
{
    /// <summary>
    /// Creates the windows that server messages open by themselves (dialogue, shops, trade, tutor, bank, mail ...) so they
    /// subscribe before their first message, and turns the generic UI scripts (MBox, QBox, ShowQBox, IBox, NIBox,
    /// ShowRequest, ShowRenameShip, SailorPrice, ShowFireSailor, BuyInfo) into message boxes and prompts.
    /// </summary>
    public static class GameWindows
    {
        static readonly System.Text.RegularExpressions.Regex TradeRequest =
            new System.Text.RegularExpressions.Regex(@"^(\S+) wants to trade with you", System.Text.RegularExpressions.RegexOptions.Compiled);

        public static void Register(GameUi ui)
        {
            ui.Panel<MessageBoxPanel>();
            ui.Panel<NpcDialogPanel>();
            ui.Panel<ShopPanel>();
            ui.Panel<QuantityPanel>();
            ui.Panel<InventoryPanel>();
            ui.Panel<TradePanel>();
            ui.Panel<SkillTutorPanel>();
            ui.Panel<BankPanel>();
            ui.Panel<WarehousePanel>();
            ui.Panel<LootPanel>();
            ui.Panel<FindingNoticePanel>();
            ui.Panel<TreasureMapPanel>();
            ui.Panel<MailPanel>();
            ui.Panel<GuildPanel>();
            ui.Panel<PartyPanel>();
            ui.Panel<FleetPanel>();
            ui.Panel<DockPanel>();
            ui.Panel<RebuildPanel>();
            ui.Panel<DyePanel>();
            ui.Panel<MyShipsPanel>();
            ui.Panel<CompanyShipPanel>();
            ui.Panel<RoadDonePanel>();
            ui.Panel<WorldMapPanel>();
            ui.Panel<ComposePanel>();
            ui.Panel<WorkshopPanel>();
            ui.Panel<BoothPanel>();
            ui.Panel<BoothBuyPanel>();
            ui.Panel<BoothOtherPanel>();
            ui.Panel<SysHistoryPanel>();
            ui.Panel<ExitOffingPanel>();
            ui.Panel<BoardingPanel>();
            ui.Panel<BountyBoardPanel>();
            ui.Script += (cmd, m) => OnScript(ui, cmd, m);
            ui.SystemMessage += m =>
            {
                // "X wants to trade with you. Select X and click Exchange to accept."
                var match = TradeRequest.Match(OpenVCO.Core.Loc.ToEnglish(m.Text ?? ""));
                if (!match.Success) return;
                string name = match.Groups[1].Value;
                ui.Panel<MessageBoxPanel>().Ask(name + " wants to trade with you. Trade?", () => ui.Client?.RequestTrade(name));
            };
        }

        /// <summary>Until when the next MBox is the outcome of the pirates' demand (SeaEvent BribeClosed came first).</summary>
        static float _bribeOutcomeUntil;
        /// <summary>Seconds the bribe outcome box stays up (the 0.70 notices last 5-6 s).</summary>
        const float BribeOutcomeSeconds = 6f;

        const string ArrestTag = "Arrested";
        /// <summary>Beaten down by a guard: the captain lies there, and the prison is the only way on (script "Arrested").</summary>
        internal static bool Arrested { get; private set; }

        /// <summary>He stands again (in prison, or pardoned): the arrest box goes.</summary>
        internal static void ArrestOver(GameUi ui)
        {
            if (!Arrested) return;
            Arrested = false;
            ui.Panel<MessageBoxPanel>().CloseServerBox(ArrestTag);
        }

        static void OnScript(GameUi ui, ScriptCommand cmd, ScriptMessage m)
        {
            var box = ui.Panel<MessageBoxPanel>();
            var c = ui.Client;
            switch (cmd.Verb)
            {
                case "MBox":
                {
                    // the outcome of the pirates' demand (after BribeClosed): a notice that closes by itself instead of an OK
                    // box left on screen through the fight (owner rc10); the server sends the same line as a system message
                    bool outcome = UnityEngine.Time.unscaledTime < _bribeOutcomeUntil;
                    if (outcome) _bribeOutcomeUntil = 0f;
                    box.ServerBox(cmd.Rest, false, null, autoClose: outcome ? BribeOutcomeSeconds : 0f);
                    break;
                }
                case ArrestTag:
                    // closed with Esc, the button beside the minimap does the same; the server moves him after a minute anyway
                    Arrested = true;
                    box.ServerBox(cmd.Rest, false, () => c?.Command("GoHome Dead"), tag: ArrestTag, okWord: "To the prison");
                    break;
                case "ShowShortWay":
                    // offshore exit: "Please choose" Go to the Dock / Go to the Open Sea (0.70 dlgExitOffing)
                    ui.Panel<ExitOffingPanel>().Show();
                    break;
                case "HideShortWay":
                    ui.Panel<ExitOffingPanel>().Hide();
                    break;
                case "SeaEvent" when cmd.Word(0) == "BoardingState":
                    // the deck fight's state: the 0.70 sailor order panel (map type 6) shows while it runs
                    ui.Panel<BoardingPanel>().OnState(i => int.TryParse(cmd.Word(i), out int v) ? v : 0);
                    break;
                case "SeaEvent" when cmd.Word(0) == "BoardingEnd":
                    ui.Panel<BoardingPanel>().OnEnd();
                    BoardingCrew.Clear();
                    break;
                case "SeaEvent" when cmd.Word(0) == "BoardingCrew":
                    // both crews with their HP: the HUD's crew portraits on the right (HudScreen.TickCrew)
                    BoardingCrew.Read(cmd);
                    break;
                case "SeaEvent" when cmd.Word(0) == "Fight" || cmd.Word(0) == "Bribed":
                    // the demand is answered (a fight or the money paid): a bribe question still up (answered from another
                    // path than its own buttons) goes too
                    box.CloseServerQuestion("PirateAnswer");
                    break;
                case "SeaEvent" when cmd.Word(0) == "BribeClosed":
                    // the server resolved the pirates' demand another way (chat /bribe, no answer, battle, escape, scene
                    // change): their question goes; the MBox with the outcome follows
                    box.CloseServerQuestion("PirateAnswer");
                    // after a scene change the server holds the MBox back until the load (2 s at the latest)
                    _bribeOutcomeUntil = UnityEngine.Time.unscaledTime + 20f;
                    break;
                case "QBox":
                {
                    // QBox <tok text> <cmd yes...>
                    string text = cmd.Word(0);
                    string yes = string.Join(" ", cmd.Words, 1, Math.Max(0, cmd.Words.Length - 1));
                    box.ServerBox(text, true, () => { if (yes.Length > 0) c?.Command(yes, m.ObjectId); }, null, yes);
                    break;
                }
                case "ShowQBox":
                {
                    string text = cmd.Fields.Length > 0 ? cmd.Fields[0] : "";
                    string yes = cmd.Fields.Length > 1 ? cmd.Fields[1] : "";
                    string no = cmd.Fields.Length > 2 ? cmd.Fields[2] : "";
                    box.ServerBox(text, true, () => { if (yes.Length > 0) c?.Command(yes, m.ObjectId); }, () => { if (no.Length > 0) c?.Command(no, m.ObjectId); }, yes);
                    break;
                }
                case "IBox":
                {
                    string reply = cmd.Word(0), title = cmd.Word(1), info = cmd.Word(2);
                    box.Prompt(title + (info.Length > 0 ? "\n" + info : ""), "", text => { if (text.Trim().Length > 0) c?.Command(reply + " " + text.Trim(), m.ObjectId); });
                    break;
                }
                case "NIBox":
                {
                    // NIBox <n1> <n2> <tok A> <tok B> <tok C> <cmd...>
                    string reply = string.Join(" ", cmd.Words, Math.Min(5, cmd.Words.Length), Math.Max(0, cmd.Words.Length - 5));
                    box.Prompt(cmd.Word(2) + "\n" + cmd.Word(3) + " " + cmd.Word(4), cmd.Word(0), text =>
                    {
                        if (int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) c?.Command(reply + " " + n, m.ObjectId);
                    });
                    break;
                }
                case "ShowRequest":
                {
                    string kind = cmd.Word(1);
                    box.Ask(cmd.Word(0), () => c?.Command(kind + " 1", m.ObjectId), () => c?.Command(kind + " 0", m.ObjectId));
                    break;
                }
                case "Request":
                    box.Ask(cmd.Word(0), () => c?.Command("Answer Y"), () => c?.Command("Answer N"), noFirst: cmd.Word(1) == "No");
                    break;
                case "ShowRenameShip":
                {
                    string reply = cmd.Word(0);
                    box.Prompt(UiText.Spaced(cmd.Word(1)), "", text => { if (text.Trim().Length > 0) c?.Command(reply + " " + text.Trim()); });
                    break;
                }
                case "RepairShipInfo":
                {
                    // shipyard "Repair hull and sail": RepairShipInfo RepairFee:<silver> -> confirm, then RepairShip
                    string tok = cmd.Word(0);
                    int colon = tok.IndexOf(':');
                    int.TryParse(colon >= 0 ? tok.Substring(colon + 1) : tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out int fee);
                    if (NpcDialogPanel.New && ui.Panel<NpcDialogPanel>().NpcId != 0) { ui.Panel<RepairPanel>().Offer(fee); break; }
                    box.Ask(fee > 0 ? "Repairing the hull and sails costs " + UiText.Money(fee) + " silver. Repair the ship?" : "Repair the hull and sails free of charge?",
                        () => c?.RepairShip());
                    break;
                }
                case "SailorPrice":
                    ui.Panel<QuantityPanel>().AskHire(cmd.Int(0), 99, n => c?.HireSailors(n));
                    break;
                case "ShowFireSailor":
                    ui.Panel<QuantityPanel>().AskDismiss(cmd.Int(0), n => c?.DismissSailors(n));
                    break;
                case "HaveSM":
                    ui.Screen?.GetType();
                    (ui.Screen as HudScreen)?.ShowMail(cmd.Int(0));
                    break;
                case "HaveRecvItem":
                    (ui.Screen as HudScreen)?.AddLine("<color=#ffd66e>[" + Core.Loc.Tr("Mail") + "] " + Core.Loc.Tr("A parcel is waiting for you: choose Mail in the command menu to take it.") + "</color>");
                    break;
                case "mail":
                    ui.Panel<MailPanel>().Show();
                    break;
                case "CloseMenu":
                    ui.Panel<NpcDialogPanel>().Hide();
                    break;
                case "MakingItemOK" when ui.Panel<WorkshopPanel>().IsOpen:
                case "MakingItemFailed" when ui.Panel<WorkshopPanel>().IsOpen:
                    break; // the window tells it
                case "MakingItemOK":
                    // formatstring.ini compose_ok "${0} Assembly succeed!" / compose_error "${0} Assembly failed!" (0.70 text)
                    (ui.Screen as HudScreen)?.ShowPrompt(string.Format(Core.Loc.Tr("{0} is made."), UiText.Get(cmd.Word(0)).Replace('\u0003', ' ').Trim()));
                    break;
                case "MakingItemFailed":
                    (ui.Screen as HudScreen)?.ShowPrompt(string.Format(Core.Loc.Tr("{0} could not be made."), UiText.Get(cmd.Word(0)).Replace('\u0003', ' ').Trim()));
                    break;
            }
        }
    }
}
