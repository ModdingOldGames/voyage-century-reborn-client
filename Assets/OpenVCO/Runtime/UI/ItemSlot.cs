using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// One item / skill / shortcut cell: icon, amount, cooldown sweep, hover highlight and tooltip, left / right / double
    /// click. Moving items: by default the original's sticky pick-up (<see cref="ItemPickup"/>: a left click picks the item
    /// up, its icon is the cursor and the cell greys; the next left click on a cell that takes it drops it there, a click
    /// in its own container puts it back, a click on anything else keeps it held, a left click on the 3D world is
    /// <see cref="DroppedOutside"/>, a right click or Escape cancels); with ClientConfig.DragAndDropItems drag to another
    /// cell (drop callback on the target) or out of the UI (<see cref="DroppedOutside"/>). Both modes send the same requests.
    /// </summary>
    public sealed class ItemSlot : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler
    {
        public int View, Index;
        /// <summary>Owner-defined key that identifies the content beyond View / Index (the shortcut bar: the absolute
        /// shortcut slot of the page shown); copied with a held item.</summary>
        public int Tag;
        public object Payload;
        public string Tooltip;
        public bool Draggable = true;
        /// <summary>The left click acts on the cell (shortcut bar: use it); in sticky mode a drag gesture picks it up.</summary>
        public bool ClickUses;
        public Image Frame, Icon, Cooldown, Highlight;
        public Text Count, Key;
        public bool ShowDurability;
        Image _durability;
        /// <summary>Draws the red "cannot use" mask while the player does not meet the item's requirements
        /// (<see cref="ItemUsability"/>); off for cells that only picture an item (the handbook capture).</summary>
        public bool ShowUnusable
        {
            get => _showUnusable;
            set { _showUnusable = value; RefreshUnusable(); }
        }
        bool _showUnusable = true;
        Image _unusable, _cannotUse;
        static readonly System.Collections.Generic.List<ItemSlot> Live = new System.Collections.Generic.List<ItemSlot>();
        public Action<ItemSlot> LeftClick, RightClick, DoubleClick, DroppedOutside;
        /// <summary>(target, source): an item dragged from source was dropped on this cell.</summary>
        public Action<ItemSlot, ItemSlot> Dropped;
        /// <summary>(target, source): whether <see cref="Dropped"/> acts for that source (sticky mode keeps the item held
        /// over cells that do not take it); null = whenever Dropped is set.</summary>
        public Func<ItemSlot, ItemSlot, bool> Accepts;
        /// <summary>Sticky mode: a window mode that takes the left click before a pick-up (shop Sell, mail); true = handled.</summary>
        public Func<ItemSlot, bool> ClickFirst;
        /// <summary>A held item's snapshot: the cell it was picked up from.</summary>
        public ItemSlot Origin { get; private set; }

        /// <summary>When another article came into this cell, and when a mouse button last went down (ItemPickup.ChangedUnderHand).</summary>
        float _changedAt = -1;
        static float _pressedAt = float.MaxValue;
        /// <summary>A click without a mouse (AgentBridge) is pressed and released now.</summary>
        public static void PressedNow() => _pressedAt = Time.unscaledTime;

        static ItemSlot _dragging;
        static Image _ghost;
        static ItemSlot _held;
        static bool _swallowRight;
        /// <summary>Sticky mode: the cell whose drag gesture picked up the held item (its release drops it, ItemPickup.DragRelease).</summary>
        static ItemSlot _stickyDrag;

        public bool HasItem => Payload != null;
        /// <summary>The item carried by the cursor: dragged (drag-and-drop) or picked up (sticky).</summary>
        public static ItemSlot Dragging => _dragging != null ? _dragging : Held;
        /// <summary>Sticky mode: the picked-up item (a snapshot: View / Index / Tag / Payload as picked, <see cref="Origin"/>
        /// the cell), null when nothing is held.</summary>
        public static ItemSlot Held => _held != null && _held.HasItem ? _held : null;
        /// <summary>True for the original's sticky pick-up (default), false for drag-and-drop (option).</summary>
        public static bool Sticky => !Core.ClientConfig.Current.DragAndDropItems;
        /// <summary>The cell under the pointer (window modes show their cursor only over the cells they act on).</summary>
        public static ItemSlot Hovered { get; private set; }

        public static ItemSlot Create(RectTransform rt, bool frame)
        {
            var slot = rt.gameObject.AddComponent<ItemSlot>();
            Live.Add(slot);
            ItemUsability.EnsureRunner();
            var bg = UiKit.Paint(rt.gameObject, frame ? UiStyle.Slot : UiStyle.White, frame ? Color.white : new Color(0, 0, 0, 0.001f), true);
            slot.Frame = bg;
            float inset = SlotFit.Inset(Mathf.Min(rt.rect.width, rt.rect.height));
            var icon = UiKit.Stretch(rt, "icon", inset, inset, inset, inset);
            icon.pivot = new Vector2(0.5f, 0.5f); // a picture that is not square stands in the middle, too
            slot.Icon = UiKit.Paint(icon.gameObject, null, Color.white);
            slot.Icon.preserveAspect = true;
            slot.Icon.enabled = false;
            var cd = UiKit.Stretch(rt, "cooldown", inset, inset, inset, inset);
            slot.Cooldown = UiKit.Paint(cd.gameObject, UiStyle.White, new Color(0, 0, 0, 0.62f));
            slot.Cooldown.type = Image.Type.Filled;
            slot.Cooldown.fillMethod = Image.FillMethod.Radial360;
            slot.Cooldown.fillOrigin = (int)Image.Origin360.Top;
            slot.Cooldown.fillClockwise = false;
            slot.Cooldown.fillAmount = 0;
            var hl = UiKit.Stretch(rt, "highlight", 1, 1, 1, 1);
            slot.Highlight = UiKit.Paint(hl.gameObject, UiStyle.CellHover, Color.white);
            slot.Highlight.enabled = false;
            var count = UiKit.Stretch(rt, "count", 2, 2, 3, 1);
            slot.Count = UiKit.Text(count.gameObject, "", 11, Color.white, TextAnchor.LowerRight);
            var key = UiKit.Stretch(rt, "key", 2, 1, 2, 2);
            slot.Key = UiKit.Text(key.gameObject, "", 10, UiStyle.Gold, TextAnchor.UpperLeft);
            return slot;
        }

        static readonly Vector3[] Corners = new Vector3[4];

        void LateUpdate()
        {
            if (!transform.hasChanged) return;
            transform.hasChanged = false;
            Fit();
        }

        /// <summary>Puts the picture, the cooldown and the durability strip on whole screen pixels, with the same edge on all four
        /// sides (<see cref="SlotFit"/>); again whenever the window moves or the screen changes its size.</summary>
        void Fit()
        {
            var rt = (RectTransform)transform;
            float scale = rt.lossyScale.x;
            if (scale <= 0.01f) return;
            rt.GetWorldCorners(Corners);
            Vector2 min = Corners[0], max = Corners[2];
            float inset = SlotFit.Inset(Mathf.Min(rt.rect.width, rt.rect.height));
            var (left, right) = SlotFit.Edges(min.x, max.x, inset, scale);
            var (bottom, top) = SlotFit.Edges(min.y, max.y, inset, scale);
            var low = new Vector2(left - min.x, bottom - min.y) / scale;
            var high = new Vector2(right - max.x, top - max.y) / scale;
            Place(Icon.rectTransform, low, high);
            Place(Cooldown.rectTransform, low, high);
            if (_durability == null) return;
            var track = (RectTransform)_durability.transform.parent;
            Place(track, low, new Vector2(high.x, low.y + SlotFit.Thick(SlotFit.Strip, scale) / scale));
            Place(_durability.rectTransform, Vector2.zero, new Vector2(0, -SlotFit.Thick(SlotFit.StripLine, scale) / scale));
        }

        static void Place(RectTransform rt, Vector2 low, Vector2 high)
        {
            rt.offsetMin = low;
            rt.offsetMax = high;
        }

        public void Set(Sprite icon, int count, object payload, string tooltip)
        {
            if (_hovered && tooltip != Tooltip)
            {
                if (string.IsNullOrEmpty(tooltip)) UiTooltip.Hide();
                else UiTooltip.Show(MarketQuotes.Decorate(tooltip, payload), (RectTransform)transform, true);
            }
            if (NameOf(payload) != NameOf(Payload)) _changedAt = Time.unscaledTime;
            Payload = payload;
            Tooltip = tooltip;
            if (ShowDurability) UpdateDurability(payload as System.Collections.Generic.IDictionary<string, object>);
            Icon.sprite = icon;
            Icon.preserveAspect = icon == null || !SlotFit.Square(icon.rect.width, icon.rect.height);
            Icon.enabled = icon != null;
            if (icon == null && payload != null)
            {
                // no picture in this install: a small gold token so the cell still reads as occupied
                Icon.sprite = UiStyle.Circle;
                Icon.color = new Color(0.85f, 0.7f, 0.35f, 0.8f);
                Icon.enabled = true;
            }
            else Icon.color = Color.white;
            Count.text = count > 1 ? count.ToString() : "";
            RefreshUnusable();
            if (IsHeldOrigin())
            {
                // the held item changed under the cursor (used up elsewhere, replaced by the server): drop the hold
                if (NameOf(payload) != NameOf(_held.Payload)) CancelHeld();
                else { _held.Payload = payload; Icon.color = Taken; }
            }
        }

        void UpdateDurability(System.Collections.Generic.IDictionary<string, object> item)
        {
            int max = item == null ? 0 : UiText.Int(item, "DFGMax");
            if (max <= 0 && _durability == null) return;
            if (_durability == null)
            {
                // over the picture's lower edge: under it the strip pushed the picture up and out of the middle
                var track = UiKit.Stretch(transform, "durability");
                track.anchorMax = new Vector2(1, 0);
                UiKit.Paint(track.gameObject, UiStyle.White, new Color(0.06f, 0.045f, 0.02f));
                var fill = UiKit.Stretch(track, "remaining");
                _durability = UiKit.Paint(fill.gameObject, UiStyle.White, Color.white);
                _durability.type = Image.Type.Filled;
                _durability.fillMethod = Image.FillMethod.Horizontal;
                _durability.fillOrigin = (int)Image.OriginHorizontal.Left;
                Fit();
            }
            _durability.transform.parent.gameObject.SetActive(max > 0);
            if (max <= 0) return;
            float fraction = Mathf.Clamp01((float)UiText.Int(item, "DFG", max) / max);
            _durability.fillAmount = fraction;
            _durability.color = fraction <= 0.2f ? new Color(1f, 0.21f, 0.1f)
                : fraction <= 0.5f ? new Color(1f, 0.72f, 0.12f) : new Color(0.36f, 0.91f, 0.27f);
        }

        public void Clear()
        {
            // the item left this slot under the pointer (equipped, sold, moved): its tooltip goes with it
            if (_hovered && !string.IsNullOrEmpty(Tooltip)) UiTooltip.Hide();
            if (_durability != null) UpdateDurability(null);
            Payload = null;
            Tooltip = null;
            Icon.enabled = false;
            Count.text = "";
            Cooldown.fillAmount = 0;
            RefreshUnusable();
            if (IsHeldOrigin()) CancelHeld();
        }

        /// <summary>Shows or hides the red mask over the whole cell (above the icon, below cooldown, highlight and amount),
        /// as the 0.70 grid draws its DrawDisable square.</summary>
        public void RefreshUnusable()
        {
            SlotUnlocks.Badge(transform, ref _cannotUse, _showUnusable ? Payload as System.Collections.Generic.IDictionary<string, object> : null);
            bool on = _showUnusable && Payload is System.Collections.Generic.IDictionary<string, object> item
                      && (ItemUsability.Unusable(item) || View == OpenVCO.Protocol.ViewId.TradeGoods && ItemUsability.GoodsAboveTrade(item, ItemUsability.Current));
            if (!on)
            {
                if (_unusable != null) _unusable.enabled = false;
                return;
            }
            if (_unusable == null)
            {
                var rt = UiKit.Stretch(transform, "unusable", 1, 1, 1, 1);
                rt.SetSiblingIndex(Icon.transform.GetSiblingIndex() + 1);
                _unusable = UiKit.Paint(rt.gameObject, ItemUsability.Mask, Color.white);
                _unusable.type = Image.Type.Simple;
            }
            _unusable.enabled = true;
        }

        /// <summary>The player's skills, look, rank or ship changed: every cell redraws its mask.</summary>
        public static void RefreshUnusableAll()
        {
            for (int i = Live.Count - 1; i >= 0; i--)
            {
                var s = Live[i];
                if (s == null) { Live.RemoveAt(i); continue; }
                s.RefreshUnusable();
                s.Tooltip = ItemUsability.Renewed(s.Tooltip, s.Payload as System.Collections.Generic.IDictionary<string, object>);
            }
        }

        void OnDestroy() => Live.Remove(this);

        public void SetCooldown(float fraction) => Cooldown.fillAmount = Mathf.Clamp01(fraction);

        // ---- sticky pick-up -------------------------------------------------------------------------------------------

        static readonly Color Taken = new Color(0.45f, 0.45f, 0.45f, 0.55f);

        Color _ownColor = Color.white;

        /// <summary>The icon's own colour (red: can not be used now). A cell whose icon is on the cursor stays grey and takes the
        /// colour when the icon comes back; putting it back made a red icon look usable (Cod 2026-12-24 UI-07).</summary>
        public Color IconColor
        {
            set
            {
                _ownColor = value;
                if (Icon != null && !IsHeldOrigin() && Icon.color != value) Icon.color = value;
            }
        }

        /// <summary>This cell shows the content the held item was picked from (same container, index and tag).</summary>
        bool IsHeldOrigin() => _held != null && _held.Origin == this && View == _held.View && Index == _held.Index && Tag == _held.Tag;

        static string NameOf(object payload) =>
            payload is System.Collections.Generic.IDictionary<string, object> d ? (d.TryGetValue("Name", out var n) ? Convert.ToString(n) : "") : payload as string ?? payload?.ToString();

        bool AcceptsDrop(ItemSlot source) => Dropped != null && (Accepts == null || Accepts(this, source));

        void PickUp()
        {
            CancelHeld();
            if (_held == null)
            {
                var rt = UiKit.Node(VcoUi.Canvas.transform, "held-item", 0, 0, 34, 34);
                _held = Create(rt, false);
                rt.gameObject.SetActive(false);
            }
            _held.Set(Icon.sprite, 0, Payload, null);
            _held.View = View;
            _held.Index = Index;
            _held.Tag = Tag;
            _held.Origin = this;
            _ownColor = Icon.color;
            Icon.color = Taken;
            UiTooltip.Hide();
            Audio.ItemSounds.PickUp(Payload);
            if (!VcoCursor.CarriesIcon(Icon.sprite)) MakeGhost(Icon.sprite);
        }

        /// <summary>Puts a held item back where it was (right click, Escape, a window closing, a scene change, the item
        /// changing under it). True when something was held.</summary>
        public static bool CancelHeld()
        {
            _stickyDrag = null;
            if (_held == null || _held.Payload == null) return false;
            var origin = _held.Origin;
            _held.Payload = null;
            _held.Origin = null;
            if (origin != null && origin.Icon != null && origin.Icon.enabled && origin.Icon.sprite != UiStyle.Circle) origin.Icon.color = origin._ownColor;
            DestroyGhost();
            return true;
        }

        void DropHeldHere()
        {
            var source = _held;
            Audio.ItemSounds.Play(source.Payload);
            try { Dropped?.Invoke(this, source); }
            finally { CancelHeld(); }
        }

        /// <summary>The held item goes into a window that takes it anywhere (ItemDropZone).</summary>
        public static void PutHeld(ItemDropZone zone)
        {
            var source = Held;
            if (source == null || !zone.Takes(source)) return;
            Audio.ItemSounds.Play(source.Payload);
            try { zone.Put(source); }
            finally { CancelHeld(); }
        }

        /// <summary>A left press on the 3D world while an item is held: the source's "dropped outside" action (discard asked
        /// first, unequip, remove the shortcut); without one the item goes back.</summary>
        public static void DropHeldOutside()
        {
            var source = Held;
            if (source == null) return;
            var origin = source.Origin;
            try { if (origin != null) origin.DroppedOutside?.Invoke(source); }
            finally { CancelHeld(); }
        }

        /// <summary>Per frame (VcoCursor.LateUpdate): right button cancels anywhere, the fallback ghost follows the pointer,
        /// a destroyed / hidden origin ends the hold.</summary>
        public static void TickHeld()
        {
            var mouse = Core.VcoInput.MouseDevice;
            if (mouse == null) _pressedAt = float.MaxValue;
            else if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame) PressedNow();
            // drag-and-drop: the source went away mid-drag (its window closed, the scene changed) or the button is up
            // without an end-drag event: end the drag so the icon cursor does not stay
            if (_dragging != null && (!_dragging || !_dragging.isActiveAndEnabled || mouse == null || !mouse.leftButton.isPressed))
            {
                _dragging = null;
                DestroyGhost();
            }
            if (Held == null)
            {
                if (mouse == null || !mouse.rightButton.isPressed) _swallowRight = false;
                return;
            }
            var origin = _held.Origin;
            if (origin == null || !origin.isActiveAndEnabled || !Sticky) { CancelHeld(); return; }
            if (mouse != null && mouse.rightButton.wasPressedThisFrame)
            {
                _swallowRight = true;
                CancelHeld();
                return;
            }
            if (_ghost != null && mouse != null)
            {
                var parent = (RectTransform)_ghost.transform.parent;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, mouse.position.ReadValue(), null, out var local))
                {
                    var rt = (RectTransform)_ghost.transform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0f, 1f);
                    rt.anchoredPosition = local;
                    rt.SetAsLastSibling();
                }
            }
        }

        static void MakeGhost(Sprite sprite)
        {
            DestroyGhost();
            var canvas = VcoUi.Canvas.transform;
            var rt = UiKit.Node(canvas, "drag-ghost", 0, 0, 32, 32);
            rt.pivot = new Vector2(0.5f, 0.5f);
            _ghost = UiKit.Paint(rt.gameObject, sprite, new Color(1, 1, 1, 0.85f));
            _ghost.preserveAspect = true;
            rt.SetAsLastSibling();
        }

        static void DestroyGhost()
        {
            if (_ghost != null) Destroy(_ghost.gameObject);
            _ghost = null;
        }

        // ---- pointer --------------------------------------------------------------------------------------------------

        public void OnPointerClick(PointerEventData e)
        {
            if (ItemPickup.ChangedUnderHand(_changedAt, _pressedAt)) return;
            if (!Sticky)
            {
                if (e.dragging) return;
                if (e.button == PointerEventData.InputButton.Right) RightClick?.Invoke(this);
                else if (e.button == PointerEventData.InputButton.Left)
                {
                    if (e.clickCount >= 2 && (DoubleClick != null || RightClick != null)) (DoubleClick ?? RightClick)(this);
                    else LeftClick?.Invoke(this);
                }
                return;
            }
            if (e.button == PointerEventData.InputButton.Right)
            {
                // the press already cancelled a held item (TickHeld); the release must not use the cell under it
                if (_swallowRight) { _swallowRight = false; return; }
                if (ItemPickup.RightClick(Held != null) == PickupAction.RightClick && !e.dragging) RightClick?.Invoke(this);
                else CancelHeld();
                return;
            }
            if (e.button != PointerEventData.InputButton.Left || e.dragging) return;
            var held = Held;
            bool wasOrigin = held != null && IsHeldOrigin();
            if (held == null && ClickFirst != null && ClickFirst(this)) return;
            var action = ItemPickup.LeftClick(held != null, wasOrigin, held != null && AcceptsDrop(held),
                held != null && held.View == View, HasItem, Draggable, ClickUses);
            switch (action)
            {
                case PickupAction.PickUp: PickUp(); break;
                case PickupAction.Drop: DropHeldHere(); break;
                case PickupAction.PutBack:
                    CancelHeld();
                    // a double click on an item still uses / equips it (first click picked it up, the second puts it back)
                    if (wasOrigin && e.clickCount >= 2 && (DoubleClick != null || RightClick != null)) (DoubleClick ?? RightClick)(this);
                    break;
                case PickupAction.LeftClick:
                    if (e.clickCount >= 2 && (DoubleClick != null || RightClick != null)) (DoubleClick ?? RightClick)(this);
                    else LeftClick?.Invoke(this);
                    break;
            }
        }

        bool _hovered;

        public void OnPointerEnter(PointerEventData e)
        {
            _hovered = true;
            Hovered = this;
            Highlight.enabled = true;
            if (!string.IsNullOrEmpty(Tooltip) && Held == null) UiTooltip.Show(MarketQuotes.Decorate(Tooltip, Payload), (RectTransform)transform, true);
        }

        public void OnPointerExit(PointerEventData e)
        {
            _hovered = false;
            if (Hovered == this) Hovered = null;
            Highlight.enabled = false;
            UiTooltip.Hide();
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            if (Sticky)
            {
                // the original has no drag: a drag gesture picks the item up like a click (the shortcut bar's only way, as
                // its click uses the shortcut); the release does not drop it, the next click does
                if (ItemPickup.DragStart(Held != null, HasItem, Draggable) == PickupAction.PickUp) { PickUp(); _stickyDrag = this; }
                return;
            }
            if (!HasItem || !Draggable) return;
            _dragging = this;
            UiTooltip.Hide();
            Audio.ItemSounds.PickUp(Payload);
            // the original carries the item's icon as the cursor itself (top-left at the pointer, audit 101)
            if (VcoCursor.CarriesIcon(Icon.sprite)) return;
            MakeGhost(Icon.sprite);
            MoveGhost(e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (_dragging == this) MoveGhost(e);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (Sticky && _stickyDrag == this)
            {
                _stickyDrag = null;
                var held = Held;
                if (held == null || held.Origin != this) return;
                var under = e.pointerCurrentRaycast.gameObject;
                var zone = under != null ? under.GetComponentInParent<ItemDropZone>() : null;
                if (zone != null && zone.Takes(held)) { PutHeld(zone); return; }
                var target = under != null ? under.GetComponentInParent<ItemSlot>() : null;
                switch (ItemPickup.DragRelease(true, under != null, target == this, target != null && target.AcceptsDrop(held), ClickUses, Slipped(e)))
                {
                    case PickupAction.Drop: target.DropHeldHere(); break;
                    case PickupAction.Outside: DropHeldOutside(); break;
                    case PickupAction.Cancel: CancelHeld(); break;
                    case PickupAction.LeftClick: CancelHeld(); LeftClick?.Invoke(this); break;
                }
                return;
            }
            if (_dragging != this) return;
            DestroyGhost();
            bool overUi = e.pointerCurrentRaycast.gameObject != null;
            _dragging = null;
            if (ClickUses && Slipped(e)) { LeftClick?.Invoke(this); return; }
            if (!overUi) DroppedOutside?.Invoke(this);
        }

        /// <summary>The pointer moved only a little between press and release: a click whose hand slipped, not a move.</summary>
        static bool Slipped(PointerEventData e)
        {
            float scale = VcoUi.Canvas != null ? Mathf.Max(0.01f, VcoUi.Canvas.transform.lossyScale.x) : 1f;
            return ItemPickup.IsSlip(e.position.x - e.pressPosition.x, e.position.y - e.pressPosition.y, scale);
        }

        public void OnDrop(PointerEventData e)
        {
            var source = _dragging;
            if (source != null && source.ClickUses && Slipped(e)) return; // OnEndDrag uses it
            if (source != null && source != this) { Audio.ItemSounds.Play(source.Payload); Dropped?.Invoke(this, source); }
        }

        static void MoveGhost(PointerEventData e)
        {
            if (_ghost == null) return;
            var parent = (RectTransform)_ghost.transform.parent;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.position, e.pressEventCamera, out var local))
            {
                var rt = (RectTransform)_ghost.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = local;
            }
        }

        void OnDisable()
        {
            if (Hovered == this) Hovered = null;
            _hovered = false;
            if (Highlight != null) Highlight.enabled = false;
            // the window holding the picked-up item closed: it stays where it was
            if (_held != null && _held.Origin == this) CancelHeld();
            if (_dragging == this) { _dragging = null; DestroyGhost(); }
        }
    }
}
