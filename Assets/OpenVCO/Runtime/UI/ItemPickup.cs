namespace OpenVCO.UI
{
    /// <summary>What a mouse click does to an item cell (pure rules, no Unity: unit-testable).</summary>
    public enum PickupAction
    {
        /// <summary>Nothing happens.</summary>
        None,
        /// <summary>Sticky mode: the item is picked up (its icon becomes the cursor, the cell greys).</summary>
        PickUp,
        /// <summary>The held item goes onto the clicked cell (the target's drop request: equip, store, offer, shortcut ...).</summary>
        Drop,
        /// <summary>The held item goes back where it came from (no request).</summary>
        PutBack,
        /// <summary>Invalid place: the item stays held.</summary>
        Keep,
        /// <summary>Right click / Escape: the item stays where it was.</summary>
        Cancel,
        /// <summary>The cell's own left-click action (use a shortcut, take out of the warehouse, buy ...).</summary>
        LeftClick,
        /// <summary>The cell's own right-click action (use / equip / unequip ...).</summary>
        RightClick,
        /// <summary>Left click outside every window: the source's "dropped outside" action (discard asked first, unequip,
        /// remove the shortcut), as dragging out of the windows does.</summary>
        Outside,
    }

    /// <summary>
    /// The original's sticky item move (0.70 client, cursor audit 101: a left click picks the item up and its 32x32 icon is
    /// the cursor, the next left click puts it down; protocol: the server keeps a "hand", view 5, Select / HandToShortcut /
    /// Chuck) decided client-side: OpenVCO keeps the requests the drag-and-drop code sends. Option: ClientConfig
    /// DragAndDropItems (GAME FUNCTIONS "Drag and drop items") restores drag-and-drop.
    /// </summary>
    public static class ItemPickup
    {
        /// <summary>A left click on a cell.</summary>
        /// <param name="holding">an item is held</param>
        /// <param name="isOrigin">the clicked cell is the one the held item came from (same container and index)</param>
        /// <param name="accepts">the clicked cell has a drop action for the held item</param>
        /// <param name="sameContainer">the clicked cell is in the held item's container (bag tab, equipment, shortcut bar)</param>
        /// <param name="hasItem">the clicked cell holds something</param>
        /// <param name="pickable">the cell's content may be picked up (ItemSlot.Draggable)</param>
        /// <param name="clickUses">the cell's left click acts (shortcut bar: a click uses it, a drag gesture picks it up)</param>
        public static PickupAction LeftClick(bool holding, bool isOrigin, bool accepts, bool sameContainer, bool hasItem, bool pickable, bool clickUses)
        {
            if (holding)
            {
                if (isOrigin) return PickupAction.PutBack;
                if (accepts) return PickupAction.Drop;
                // a click elsewhere in the same container puts it back (equipment, shortcut bar; bag and ship cells accept
                // their own page's articles and move them, SlotMoves, unless the server is older than that)
                return sameContainer ? PickupAction.PutBack : PickupAction.Keep;
            }
            if (hasItem && pickable && !clickUses) return PickupAction.PickUp;
            return PickupAction.LeftClick;
        }

        /// <summary>A right click on a cell: cancels a held item, else the cell's right-click action (use / equip).</summary>
        public static PickupAction RightClick(bool holding) => holding ? PickupAction.Cancel : PickupAction.RightClick;

        /// <summary>A drag gesture starting on a cell in sticky mode: picks up what a click would not (shortcut bar), or
        /// what a click would; never while something is held.</summary>
        public static PickupAction DragStart(bool holding, bool hasItem, bool pickable) =>
            !holding && hasItem && pickable ? PickupAction.PickUp : PickupAction.None;

        /// <summary>
        /// Sticky mode: the release of the drag gesture that picked the item up (Soldier96 rc6 SKILL-01: an icon dragged off
        /// the shortcut bar stayed on the cursor). Over a cell that takes it: dropped there; over the 3D world (no window):
        /// the source's "dropped outside" action (the shortcut is removed); over its own cell or other UI: still held, and the
        /// next click decides, as before. A cell whose left click acts (the shortcut bars, <paramref name="clickUses"/>) never
        /// keeps it held: released over itself it is a click (used), over other UI it goes back. Soldier96 2026-12-18 SKILL-07:
        /// a click that moved a few pixels picked the shortcut up, it stayed on the cursor over its own cell, and the next left
        /// click on the world removed it from the bar. Cod 2026-12-24 UI-07: a click near the cell's edge whose hand slips
        /// (<see cref="IsSlip"/>) ended on the neighbour cell and moved the shortcut there: it is a click as well.
        /// </summary>
        public static PickupAction DragRelease(bool holding, bool overUi, bool overOrigin, bool accepts, bool clickUses = false, bool slip = false) =>
            !holding ? PickupAction.None : clickUses && slip ? PickupAction.LeftClick : !overUi ? PickupAction.Outside : !overOrigin && accepts ? PickupAction.Drop
                : clickUses ? (overOrigin ? PickupAction.LeftClick : PickupAction.Cancel) : PickupAction.Keep;

        /// <summary>How far (in 1024 x 768 window units) a press may slip and still be a click: under half a cell of the bar
        /// (39 apart), over the drag threshold of 10 screen pixels [OpenVCO].</summary>
        public const float SlipDistance = 14f;

        /// <summary>The way from press to release (screen pixels, <paramref name="scale"/> pixels per window unit) is a slip.</summary>
        public static bool IsSlip(float dx, float dy, float scale) => dx * dx + dy * dy < SlipDistance * SlipDistance * scale * scale;

        /// <summary>Another article came into the cell between the press and the release (times in seconds): the hand meant the one
        /// before it, so the click does nothing.</summary>
        public static bool ChangedUnderHand(float changedAt, float pressedAt) => changedAt > pressedAt;

        /// <summary>A mouse press on the 3D world (no window under the pointer).</summary>
        public static PickupAction WorldPress(bool holding, bool left, bool right) =>
            !holding ? PickupAction.None : right ? PickupAction.Cancel : left ? PickupAction.Outside : PickupAction.Keep;
    }
}
