using System.Collections.Generic;

namespace OpenVCO.UI
{
    /// <summary>
    /// Moving an article to another cell of its page (bag tabs, ship Equip / Article): an empty cell takes it, the same
    /// article piles up, any other changes places with it. The server decides (MoveBagItem, ClientSession.BagMoves); the
    /// article's key goes along, so a request that comes too late moves nothing.
    /// </summary>
    public static class SlotMoves
    {
        /// <summary>True when <paramref name="source"/> may go to <paramref name="target"/>. Not while a question or an amount
        /// is open: those remember the cell they ask about (sell, post, throw away).</summary>
        public static bool Accepts(ItemSlot target, ItemSlot source) =>
            SlotUnlocks.Moves && source.HasItem && source.View == target.View && source.Index != target.Index
            && GameUi.Instance is GameUi ui && !ui.Panel<MessageBoxPanel>().IsOpen && !ui.Panel<QuantityPanel>().IsOpen;

        /// <summary>Asks the server for the move; false when this is not one.</summary>
        public static bool Send(ItemSlot target, ItemSlot source)
        {
            if (!Accepts(target, source) || !(source.Payload is IDictionary<string, object> item)) return false;
            string key = UiText.Str(item, "Name");
            if (string.IsNullOrEmpty(key)) return false;
            Feeds.Send("MoveBagItem " + source.View + " " + source.Index + " " + target.Index + " " + key);
            return true;
        }
    }
}
