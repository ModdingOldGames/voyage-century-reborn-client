using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Game;
using OpenVCO.Protocol;

namespace OpenVCO.UI
{
    /// <summary>
    /// What happens to an article clicked or dragged onto the world: the captain is asked once whether to put it on the ground,
    /// where everybody sees it (server ClientSession.GroundItems), or to destroy it. The ship's pages, and everything at sea, can
    /// only be destroyed. The server is told which article and how many: when the slot holds something else by the time of the
    /// answer it says so, and nothing is lost.
    /// </summary>
    public static class PutAway
    {
        public static void Ask(GameUi ui, GameClient client, ItemSlot cell)
        {
            if (client == null || !cell.HasItem || !(cell.Payload is IDictionary<string, object> item)) return;
            int view = cell.View, index = cell.Index, amount = UiText.Int(item, "Amount", 1);
            string key = UiText.Str(item, "Name");
            string name = Loc.Tr(UiText.ItemName(item)); // its own entry: a name inside a sentence is not translated with it
            var box = ui.Panel<MessageBoxPanel>();

            void Destroy(int pieces)
            {
                Audio.ItemSounds.Play(item);
                if (SlotUnlocks.Drops) client.DestroyItem(view, index, pieces, key);
                else client.DiscardItem(view, index); // a server up to rc12: the whole stack
            }

            void Counted(string typed, System.Action<int> go)
            {
                if (int.TryParse(typed.Trim(), out int pieces) && pieces >= 1 && pieces <= amount) go(pieces);
                else (ui.Screen as HudScreen)?.ShowPrompt(string.Format(Loc.Tr("Type an amount from 1 to {0}."), amount));
            }

            if (!SlotUnlocks.Drops || WorldController.SelfAtSea || !OnGround(view))
            {
                if (amount > 1 && SlotUnlocks.Drops && (OnGround(view) || Aboard(view)))
                {
                    box.Prompt(string.Format(Loc.Tr("Destroy {0} for good? How many of {1}?"), name, amount), amount.ToString(), typed => Counted(typed, Destroy));
                    return;
                }
                string label = (amount > 1 ? amount + " x " : "") + name;
                box.Ask(string.Format(Loc.Tr("Destroy {0}? It will be gone for good."), label), () => Destroy(amount));
                return;
            }

            void Drop(int pieces)
            {
                Audio.ItemSounds.Play(item);
                client.DropItem(view, index, pieces, key);
            }

            if (amount <= 1)
            {
                box.Choose(string.Format(Loc.Tr("Put {0} on the ground, or destroy it for good?"), name), null, "Drop", _ => Drop(1), "Destroy", _ => Destroy(1));
                return;
            }
            box.Choose(string.Format(Loc.Tr("Put {0} on the ground, or destroy it for good? How many of {1}?"), name, amount), amount.ToString(),
                "Drop", typed => Counted(typed, Drop), "Destroy", typed => Counted(typed, Destroy));
        }

        /// <summary>The ship's pages whose stacks can be destroyed in part; a cell of the magazine always goes whole.</summary>
        static bool Aboard(int view) => view == ViewId.ShipEquip || view == ViewId.ShipArticle || view == ViewId.Cargo;

        static bool OnGround(int view) => view == ViewId.BagEquip || view == ViewId.BagArticle || view == ViewId.BagItems;
    }
}
