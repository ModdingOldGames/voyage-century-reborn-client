using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Core;
using OpenVCO.Protocol;

namespace OpenVCO.UI
{
    /// <summary>
    /// The player's own pack animal as the server tells it (scPackTrain) and what the windows ask of it (PackTrain ...; server
    /// ClientSession.PackTrain, docs/protocol.md). The server decides everything; the article's key goes along with each request, so
    /// one that comes too late moves nothing.
    /// </summary>
    public static class PackTrain
    {
        /// <summary>Its kind as the server names it (donkey, mule, horse), "" without an animal.</summary>
        public static string Kind { get; private set; } = "";
        public static string Name { get; private set; } = "";
        public static bool Out { get; private set; }
        public static bool LoadsFinds { get; private set; }
        public static bool Lent { get; private set; }
        public static int Slots { get; private set; }
        public static float Load { get; private set; }
        public static float LoadMax { get; private set; }
        public static string[] Owned { get; private set; } = Array.Empty<string>();
        public static bool Has => Kind.Length > 0;
        /// <summary>What a kind is called in the player's language.</summary>
        public static string KindName(string kind) => Loc.Tr(kind == "horse" ? "Pack Horse" : kind == "mule" ? "Mule" : "Donkey");
        public static string LoadText => Load.ToString("0.#", CultureInfo.InvariantCulture) + " / " + LoadMax.ToString("0", CultureInfo.InvariantCulture);

        public static void Clear() => (Kind, Name, Owned) = ("", "", Array.Empty<string>());

        public static void Read(string text)
        {
            var f = text.Split('\b');
            string At(int i) => i < f.Length ? f[i].Trim('\0') : "";
            float Num(int i) => float.TryParse(At(i), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;
            Kind = At(1).Trim();
            Name = At(2);
            Out = At(3) == "1";
            LoadsFinds = At(4) == "1";
            Lent = At(5) == "1";
            Slots = (int)Num(6);
            Load = Num(7);
            LoadMax = Num(8);
            Owned = At(9).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        }

        static bool FromBag(ItemSlot s) => s.View == ViewId.BagEquip || s.View == ViewId.BagArticle || s.View == ViewId.BagItems;

        /// <summary>Whether a cell of the animal's page takes this article.</summary>
        public static bool Takes(ItemSlot target, ItemSlot source) => source.HasItem && (FromBag(source) || source.View == ViewId.PackGoods && source.Index != target.Index);

        /// <summary>An article dropped on a cell of the bag; false when neither side is the animal.</summary>
        public static bool Drop(GameUi ui, ItemSlot target, ItemSlot source)
        {
            if (target.View == ViewId.PackGoods)
            {
                if (source.View == ViewId.PackGoods) Feeds.Send("PackTrain move " + source.Index + " " + target.Index + " " + Key(source));
                else Put(ui, source);
                return true;
            }
            if (source.View == ViewId.PackGoods) { Take(ui, source); return true; }
            if (source.View == ViewId.PackWorn) { Feeds.Send("PackTrain unwear " + source.Index); return true; }
            return false;
        }

        static string Key(ItemSlot cell) => UiText.Str(cell.Payload as IDictionary<string, object>, "Name");

        public static void Put(GameUi ui, ItemSlot cell)
        {
            int view = cell.View, index = cell.Index;
            if (!FromBag(cell)) return;
            Ask(ui, cell, "How many do you put on the animal?", (n, key) => Feeds.Send("PackTrain put " + view + " " + index + " " + n + " " + key));
        }

        public static void Take(GameUi ui, ItemSlot cell)
        {
            int index = cell.Index;
            Ask(ui, cell, "How many do you take off?", (n, key) => Feeds.Send("PackTrain take " + index + " " + n + " " + key));
        }

        static void Ask(GameUi ui, ItemSlot cell, string prompt, Action<int, string> go)
        {
            if (!(cell.Payload is IDictionary<string, object> item)) return;
            int amount = UiText.Int(item, "Amount", 1);
            string key = Key(cell);
            void Send(int n) { Audio.ItemSounds.Play(item); go(n, key); }
            if (amount <= 1) Send(1);
            else ui.Panel<QuantityPanel>().Ask(prompt, UiText.ItemName(item), 1, amount, 0, Send, emptyIsAll: true);
        }

        public static void Throw(GameUi ui, ItemSlot cell)
        {
            if (!(cell.Payload is IDictionary<string, object> item)) return;
            int amount = UiText.Int(item, "Amount", 1), index = cell.Index;
            string key = Key(cell), label = (amount > 1 ? amount + " x " : "") + Loc.Tr(UiText.ItemName(item));
            ui.Panel<MessageBoxPanel>().Ask(string.Format(Loc.Tr("Destroy {0}? It will be gone for good."), label), () => Feeds.Send("PackTrain throw " + index + " " + amount + " " + key));
        }

        internal static readonly string TakeHint = TipText.Hint("Right-click to take it back into your bag");
        static readonly string LoadHint = TipText.Hint("Ctrl + right-click to put it on your animal");
        static readonly string WearHint = TipText.Hint("Right-click to strap it on your animal");
        internal static string PutHint(IDictionary<string, object> item)
        {
            if (!Has) return "";
            string key = UiText.Str(item, "Name");
            for (int place = 0; place < 3; place++)
                if (World.PackAnimals.Grade(key, place) > 0) return WearHint + LoadHint;
            return LoadHint;
        }

        /// <summary>A lent donkey is seen with the simple packs, as the server shows it on the road (PackAnimalCatalog.LentLook).</summary>
        const int LentLook = 1;

        /// <summary>The grade of each pack it wears (saddle, side packs, roll), 0 without one: how it is drawn.</summary>
        public static int[] Grades()
        {
            int bare = Lent ? LentLook : 0;
            var grades = new[] { bare, bare, bare };
            var worn = UiData.View(ViewId.PackWorn);
            if (worn != null)
                for (int place = 0; place < 3; place++)
                    if (worn.Items.TryGetValue(place + 1, out var item)) grades[place] = World.PackAnimals.Grade(UiText.Str(item, "Name"), place);
            return grades;
        }

        /// <summary>The feeds of the pack animal.</summary>
        public static bool Route(GameUi ui, ScriptCommand cmd, ScriptMessage m)
        {
            switch (cmd.Verb)
            {
                case "scPackTrain":
                    Read(m.Text);
                    ui.Panel<InventoryPanel>().AnimalChanged();
                    ui.Panel<PackAnimalPanel>().AnimalChanged();
                    return true;
                case "scPackStable":
                    ui.Panel<StablePanel>().Open(m.Text);
                    return true;
            }
            return false;
        }
    }
}
