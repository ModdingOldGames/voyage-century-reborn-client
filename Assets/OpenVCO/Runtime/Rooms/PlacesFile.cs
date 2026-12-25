using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using OpenVCO.Formats.Scenes;
using OpenVCO.ItemModels;

namespace OpenVCO.Rooms
{
    public sealed class RoomPiece
    {
        public string Id = "", Game = "", Glb = "", Blocks = "box";
        public int Item;
        public Vector3 At;
        public float Turn, Scale = 1;
        public RoomWhen When = RoomWhen.Always;
        /// <summary>In a camp: the piece whose ground it stands on (a pot on a table), and its height above that ground.</summary>
        public string On = "";
        public float Lift;
        /// <summary>Of a story: its blocks are "none" unless it says otherwise.</summary>
        public string Story = "";
    }

    public sealed class RoomLight { public string Name = "", Kind = ""; public Vector3 At; public float Range, Strength = 1; public Vector3? Color; public string On = ""; public RoomWhen When = RoomWhen.Always; }
    public sealed class RoomSound { public string Name = "", Sound = ""; public Vector3 At; public float Radius; public RoomWhen When = RoomWhen.Always; }
    public sealed class RoomMaterial { public string Texture = ""; public bool Daylight; public Vector3 Tint = Vector3.One; public bool Cutout; public float Glow; }

    /// <summary>What "look" says while a state has a value; null = as before.</summary>
    public sealed class RoomLook { public RoomWhen When; public Vector3? Ambient; public float? Hour; }

    /// <summary>A room of our own as the 3D artist describes it (places.json, docs/item-models.md "Rooms"). Read without Unity, so that
    /// the check tool and the game read it alike. Unknown or missing fields are listed in Problems, not guessed.</summary>
    public sealed class PlacesFile
    {
        public string Name = "", Title = "", Kind = "hall", Shell = "", Music = "";
        public int Room;
        public bool IsCamp => Kind == "camp";
        /// <summary>A camp's place: the 0.70 scene, where its middle comes to lie, how it is turned and how far it reaches.</summary>
        public int Map;
        public float MapX, MapZ, MapTurn, Radius;
        /// <summary>Ground of a camp that stays closed whatever stands there now.</summary>
        public readonly List<RoomBlock> Closed = new List<RoomBlock>();
        public Vector3 Ambient = new Vector3(0.6f, 0.58f, 0.54f);
        public bool Fog;
        /// <summary>The sky is seen and gives light wherever "camera" is open above.</summary>
        public bool Sky;
        /// <summary>The hour that rules in this room; null = the game's.</summary>
        public float? Hour;
        public readonly List<RoomLook> Looks = new List<RoomLook>();
        public readonly List<RoomPiece> Pieces = new List<RoomPiece>();
        public readonly List<RoomPlace> Places = new List<RoomPlace>();
        public readonly List<RoomLight> Lights = new List<RoomLight>();
        public readonly List<RoomSound> Sounds = new List<RoomSound>();
        public readonly List<RoomState> States = new List<RoomState>();
        public readonly List<RoomTrigger> Triggers = new List<RoomTrigger>();
        /// <summary>The piece one clicks for a trigger, by the trigger's id.</summary>
        public readonly Dictionary<string, string> Clicked = new Dictionary<string, string>();
        public readonly List<RoomEnemy> Enemies = new List<RoomEnemy>();
        public readonly Dictionary<string, RoomMaterial> Materials = new Dictionary<string, RoomMaterial>();
        public readonly List<string> Problems = new List<string>();

        static readonly Regex Word = new Regex("^[a-z0-9][a-z0-9_-]*$", RegexOptions.CultureInvariant), Key = new Regex("^[A-Za-z0-9_-]+$", RegexOptions.CultureInvariant);

        public static PlacesFile Parse(string text)
        {
            var f = new PlacesFile();
            f.Read(JsonValue.Parse(text));
            return f;
        }

        void Bad(string what) => Problems.Add(what);

        void Fields(JsonValue o, string where, params string[] known)
        {
            if (!o.IsObject) { Bad(where + " is not an object"); return; }
            foreach (string name in o.Names) if (Array.IndexOf(known, name) < 0) Bad(where + ": unknown field \"" + name + "\"");
        }

        float Num(JsonValue o, string name, string where, float? otherwise = null, float lo = -10000, float hi = 10000)
        {
            var v = o[name];
            if (!v.Exists) { if (otherwise == null) Bad(where + ": \"" + name + "\" is missing"); return otherwise ?? 0; }
            float n = v.Float();
            if (!v.IsNumber || !(n >= lo && n <= hi)) { Bad(where + ": \"" + name + "\" must be a number from " + lo.ToString(CultureInfo.InvariantCulture) + " to " + hi.ToString(CultureInfo.InvariantCulture)); return otherwise ?? 0; }
            return n;
        }

        string Text(JsonValue o, string name, string where, string otherwise = null, params string[] allowed)
        {
            var v = o[name];
            if (!v.Exists) { if (otherwise == null) Bad(where + ": \"" + name + "\" is missing"); return otherwise ?? ""; }
            if (!v.IsString) { Bad(where + ": \"" + name + "\" must be a text"); return otherwise ?? ""; }
            string s = v.Text("");
            if (allowed.Length > 0 && Array.IndexOf(allowed, s) < 0) Bad(where + ": \"" + name + "\" is \"" + s + "\", allowed: " + string.Join(", ", allowed));
            return s;
        }

        string Id(JsonValue o, string name, string where)
        {
            string s = Text(o, name, where);
            if (s.Length > 0 && !Word.IsMatch(s)) Bad(where + ": \"" + s + "\" must be small letters, digits, _ and -");
            return s;
        }

        bool Flag(JsonValue o, string name, string where)
        {
            var v = o[name];
            if (v.Exists && v.Bool() != v.Bool(true)) Bad(where + ": \"" + name + "\" must be true or false");
            return v.Bool();
        }

        Vector3 At(JsonValue o, string where) => new Vector3(Num(o, "x", where), Num(o, "y", where), Num(o, "z", where));

        Vector3? Rgb(JsonValue o, string name, string where)
        {
            var v = o[name];
            if (!v.Exists) return null;
            if (v.Count != 3 || v.Items().Any(i => !i.IsNumber || i.Float() < 0 || i.Float() > 1)) { Bad(where + ": \"" + name + "\" must be [r, g, b] from 0 to 1"); return null; }
            return new Vector3(v[0].Float(), v[1].Float(), v[2].Float());
        }

        string Local(JsonValue o, string name, string where)
        {
            string s = Text(o, name, where);
            if (s.IndexOf('\\') >= 0 || s.IndexOf(':') >= 0 || s.StartsWith("/", StringComparison.Ordinal) || s.Split('/').Contains("..")) { Bad(where + ": \"" + s + "\" must be a file inside this folder, with /"); return ""; }
            if (s.Length > 0 && !s.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)) Bad(where + ": \"" + s + "\" is not a .glb");
            return s;
        }

        RoomWhen When(JsonValue o, string where, string field = "when")
        {
            var w = o[field];
            if (!w.Exists) return RoomWhen.Always;
            if (!w.IsObject || w.Count == 0) { Bad(where + ": \"" + field + "\" must be like {\"gate\": \"open\"}"); return RoomWhen.Always; }
            var terms = new List<string>();
            foreach (string name in w.Names)
            {
                var values = (w[name].IsArray ? w[name].Items().Select(v => v.Text("")) : new[] { w[name].Text("") }).ToList();
                var state = States.Find(s => s.Name == name);
                if (state == null) { Bad(where + ": \"" + field + "\" names the state \"" + name + "\", which there is not"); continue; }
                bool good = values.Count > 0;
                foreach (string v in values) if (Array.IndexOf(state.Values, v) < 0) { Bad(where + ": state \"" + name + "\" has no value \"" + v + "\""); good = false; }
                if (good) terms.Add(name + "=" + string.Join("|", values));
            }
            return RoomWhen.Parse(string.Join("&", terms));
        }

        void Read(JsonValue o)
        {
            Fields(o, "places.json", "format", "name", "title", "room", "kind", "shell", "look", "materials", "pieces", "places", "lights", "stories", "states", "triggers", "enemies", "sounds", "map", "closed");
            if (o["format"].Int() != 1) Bad("\"format\" must be 1");
            Name = Id(o, "name", "places.json");
            Title = Text(o, "title", "places.json", "");
            Room = (int)Num(o, "room", "places.json", null, RoomFile.First, RoomFile.Last);
            Kind = Text(o, "kind", "places.json", "hall", "hall", "dungeon", "scene", "camp");
            if (IsCamp) Camp(o);
            else
            {
                Shell = Local(o, "shell", "places.json");
                if (Room >= RoomPackage.FirstCamp && Room <= RoomPackage.LastCamp) Bad("the numbers 1997001 to 1997999 are for camps");
                foreach (string only in new[] { "map", "closed" }) if (o[only].Exists) Bad("\"" + only + "\" is only for a camp");
            }
            foreach (string must in new[] { "pieces", "places" }) if (!o[must].IsArray) Bad("\"" + must + "\" must be a list");
            var look = o["look"];
            if (look.Exists)
            {
                Fields(look, "look", "ambient", "fog", "music", "sky", "hour", "states");
                Ambient = Rgb(look, "ambient", "look") ?? Ambient;
                Fog = Flag(look, "fog", "look");
                Music = Text(look, "music", "look", "");
                Sky = Flag(look, "sky", "look");
                if (look["hour"].Exists) Hour = Num(look, "hour", "look", null, 0, 24);
            }
            foreach (string name in o["materials"].Names)
            {
                var m = o["materials"][name];
                string where = "material " + name;
                Fields(m, where, "texture", "tint", "cutout", "glow", "daylight");
                Materials[name] = new RoomMaterial { Texture = Text(m, "texture", where, ""), Daylight = Flag(m, "daylight", where), Tint = Rgb(m, "tint", where) ?? Vector3.One, Cutout = Flag(m, "cutout", where), Glow = Num(m, "glow", where, 0, 0, 1) };
            }
            // states first: everything else may refer to them
            foreach (var s in o["states"].Items())
            {
                string name = Id(s, "name", "state"), where = "state " + name;
                Fields(s, where, "name", "values", "of");
                var values = s["values"].Items().Select(v => v.Text("")).ToArray();
                if (values.Length < 2 || values.Any(v => !Word.IsMatch(v)) || values.Distinct().Count() != values.Length) Bad(where + ": \"values\" must be two or more different words in small letters");
                AddState(new RoomState { Name = name, Values = values, Personal = Text(s, "of", where, "copy", "copy", "player") == "player" });
            }
            foreach (var s in o["stories"].Items())
            {
                int last = 0;
                foreach (var step in s["steps"].Items()) last = Math.Max(last, step["step"].Int());
                if (last > 99) { Bad("story " + s["name"].Text("") + ": more than 99 steps"); last = 99; }
                AddState(new RoomState { Name = Id(s, "name", "story"), Personal = Kind == "hall" || IsCamp, Values = Enumerable.Range(0, last + 1).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray() });
            }
            foreach (var l in look["states"].Items())
            {
                const string where = "look states";
                Fields(l, where, "when", "ambient", "hour");
                if (!l["when"].Exists) Bad(where + ": \"when\" is missing");
                if (!l["ambient"].Exists && !l["hour"].Exists) Bad(where + ": \"ambient\" or \"hour\" is missing");
                Looks.Add(new RoomLook { When = When(l, where), Ambient = Rgb(l, "ambient", where), Hour = l["hour"].Exists ? Num(l, "hour", where, null, 0, 24) : (float?)null });
            }
            foreach (var p in o["pieces"].Items()) Pieces.Add(Piece(p, ""));
            foreach (var s in o["stories"].Items()) Story(s);
            foreach (var p in o["places"].Items())
            {
                string name = Id(p, "name", "place"), where = "place " + name;
                Fields(p, where, "name", "x", "y", "z", "facing", "radius");
                var at = At(p, where);
                Places.Add(new RoomPlace { Name = name, X = at.X, Y = at.Y, Z = at.Z, Facing = Num(p, "facing", where), Radius = Num(p, "radius", where, 0, 0, 20) });
            }
            foreach (var l in o["lights"].Items())
            {
                string name = Id(l, "name", "light"), where = "light " + name;
                Fields(l, where, "name", "kind", "x", "y", "z", "range", "strength", "color", "when", "on");
                Lights.Add(new RoomLight { Name = name, On = Text(l, "on", where, ""), Kind = Text(l, "kind", where, null, "candle", "lamp", "fire", "window"), At = At(l, where), Range = Num(l, "range", where, null, 2, 12), Strength = Num(l, "strength", where, 1, 0.2f, 2), Color = Rgb(l, "color", where), When = When(l, where) });
            }
            foreach (var s in o["sounds"].Items())
            {
                string name = Id(s, "name", "sound"), where = "sound " + name;
                Fields(s, where, "name", "sound", "x", "y", "z", "radius", "when");
                Sounds.Add(new RoomSound { Name = name, Sound = Text(s, "sound", where), At = At(s, where), Radius = Num(s, "radius", where, null, 2, 40), When = When(s, where) });
            }
            foreach (var e in o["enemies"].Items())
            {
                string id = Id(e, "id", "enemy"), where = "enemy " + id;
                Fields(e, where, "id", "monster", "x", "y", "z", "facing", "when", "path", "sight", "view", "calm");
                var at = At(e, where);
                string monster = Text(e, "monster", where);
                if (monster != "?" && !Key.IsMatch(monster)) Bad(where + ": \"monster\" is not a key");
                var enemy = new RoomEnemy { Id = id, Monster = monster, X = at.X, Y = at.Y, Z = at.Z, Facing = Num(e, "facing", where, 0), When = When(e, where) };
                foreach (var p in e["path"].Items()) { Fields(p, where + " path", "x", "z", "wait"); enemy.Path.Add((Num(p, "x", where), Num(p, "z", where), Num(p, "wait", where, 0, 0, 600))); }
                if (e["sight"].Exists) enemy.Sight = Num(e, "sight", where, null, 0, 20);
                enemy.View = Num(e, "view", where, 360, 30, 360);
                if (e["view"].Exists && !(enemy.Sight > 0)) Bad(where + ": \"view\" needs a \"sight\" above 0");
                if (e["calm"].Exists) enemy.Calm = When(e, where, "calm");
                Enemies.Add(enemy);
            }
            foreach (var t in o["triggers"].Items()) Triggers.Add(Trigger(t));
            Unique("piece", Pieces.Select(p => p.Id)); Unique("place", Places.Select(p => p.Name)); Unique("light", Lights.Select(p => p.Name));
            Unique("state or story", States.Select(p => p.Name)); Unique("trigger", Triggers.Select(p => p.Id)); Unique("enemy", Enemies.Select(p => p.Id)); Unique("sound", Sounds.Select(p => p.Name));
            foreach (var p in Pieces)
                if (p.Blocks != "none" && p.When.Terms.Any(t => States.Any(s => s.Name == t.State && s.Personal)))
                    Bad("piece " + p.Id + ": it is there for some players only, so \"blocks\" must be \"none\"");
            foreach (var e in Enemies) if (e.When.Terms.Concat(e.Calm == null ? e.When.Terms : e.Calm.Terms).Any(t => States.Any(s => s.Name == t.State && s.Personal))) Bad("enemy " + e.Id + ": cannot depend on a player's own state");
            foreach (var t in Triggers) if (t.Go.Length > 0 && Places.All(p => p.Name != t.Go)) Bad("trigger " + t.Id + ": there is no place \"" + t.Go + "\"");
            foreach (var t in Triggers) foreach (string e in t.Enemies) if (Enemies.All(x => x.Id != e)) Bad("trigger " + t.Id + ": there is no enemy \"" + e + "\"");
            foreach (var c in Clicked) if (Pieces.All(p => p.Id != c.Value)) Bad("trigger " + c.Key + ": there is no piece \"" + c.Value + "\"");
            if (IsCamp) CampRules();
            else foreach (string must in Kind == "hall" ? new[] { "entrance", "exit", "keeper" } : new[] { "entrance", "exit" }) if (Places.All(p => p.Name != must)) Bad("place \"" + must + "\" is missing");
            foreach (var p in Places) if (p.IsExit && p.Radius < 0.5f) Bad("place " + p.Name + ": an exit needs a \"radius\" of 0.5 or more");
            if (Kind == "hall" && Enemies.Count > 0) Bad("a hall has no enemies");
        }

        /// <summary>The surroundings' light and the hour now: the last entry of "look" / "states" that holds wins.</summary>
        public (Vector3 Ambient, float Hour) LookNow(Func<string, string> state, float hour)
        {
            var now = (Ambient, Hour: Hour ?? hour);
            foreach (var l in Looks) if (l.When.Holds(state)) now = (l.Ambient ?? now.Ambient, l.Hour ?? now.Hour);
            return now;
        }

        void Camp(JsonValue o)
        {
            if (Room < RoomPackage.FirstCamp || Room > RoomPackage.LastCamp) Bad("a camp has a number from 1997001 to 1997999");
            foreach (string not in new[] { "shell", "look", "enemies" }) if (o[not].Exists) Bad("\"" + not + "\" is not for a camp: it stands under the map's own sky, on the map's own ground");
            var map = o["map"];
            if (!map.Exists) Bad("\"map\" is missing: where the camp stands");
            else
            {
                Fields(map, "map", "scene", "x", "z", "turn", "radius");
                Map = (int)Num(map, "scene", "map", null, 1000001, 1989999);
                MapX = Num(map, "x", "map"); MapZ = Num(map, "z", "map"); MapTurn = Num(map, "turn", "map", 0, -360, 360); Radius = Num(map, "radius", "map", null, 2, 20);
            }
            foreach (var c in o["closed"].Items())
            {
                Fields(c, "closed", "x", "z", "width", "depth", "turn");
                Closed.Add(new RoomBlock { Piece = "closed", X = Num(c, "x", "closed"), Z = Num(c, "z", "closed"), HalfX = Num(c, "width", "closed", null, 0.2f, 40) / 2, HalfZ = Num(c, "depth", "closed", null, 0.2f, 40) / 2, Turn = Num(c, "turn", "closed", 0, -360, 360), Top = 2 });
            }
        }

        void CampRules()
        {
            foreach (var p in Pieces) if (p.Blocks != "none" && !p.When.IsAlways) Bad("piece " + p.Id + ": what comes and goes in a camp cannot block; \"blocks\": \"none\", and \"closed\" where nobody may ever stand");
            foreach (var p in Pieces) if (p.On.Length > 0 && !Pieces.Any(x => x.Id == p.On && x.On.Length == 0)) Bad("piece " + p.Id + ": \"on\" names \"" + p.On + "\", which is no piece standing on the ground");
            foreach (var l in Lights)
            {
                if (l.Kind == "window") Bad("light " + l.Name + ": a camp has no windows");
                if (l.On.Length > 0 && Pieces.All(x => x.Id != l.On)) Bad("light " + l.Name + ": there is no piece \"" + l.On + "\"");
            }
            float Out(float x, float z) => (float)Math.Sqrt(x * x + z * z);
            foreach (var p in Pieces) if (Out(p.At.X, p.At.Z) > Radius) Bad("piece " + p.Id + ": outside the camp's radius");
            foreach (var p in Places) if (Out(p.X, p.Z) > Radius) Bad("place " + p.Name + ": outside the camp's radius");
            foreach (var t in Triggers) if (t.On != "beaten" && Out(t.X, t.Z) > Radius) Bad("trigger " + t.Id + ": outside the camp's radius");
            foreach (var t in Triggers) if (t.On == "beaten") Bad("trigger " + t.Id + ": a camp has no enemies");
        }

        bool _onMap;

        /// <summary>A camp's own metres become the map's: turned and moved to its place, every height counted from the ground there.
        /// What has no ground under it is named in <paramref name="bad"/>.</summary>
        public void PutOnMap(Func<float, float, float?> ground, List<string> bad)
        {
            if (!IsCamp || _onMap) return;
            _onMap = true;
            double a = MapTurn * Math.PI / 180;
            float sin = (float)Math.Sin(a), cos = (float)Math.Cos(a);
            (float X, float Z) At(float x, float z) => (MapX + x * cos + z * sin, MapZ + z * cos - x * sin);
            float Floor(string what, float x, float z)
            {
                if (ground(x, z) is float y) return y;
                bad.Add(what + ": there is no ground of the map under it");
                return 0;
            }
            var floors = new Dictionary<string, float>();
            foreach (var p in Pieces.OrderBy(p => p.On.Length > 0))
            {
                var (x, z) = At(p.At.X, p.At.Z);
                float y = p.On.Length > 0 && floors.TryGetValue(p.On, out float under) ? under : Floor("piece " + p.Id, x, z);
                floors[p.Id] = y;
                p.Lift = p.At.Y;
                p.At = new Vector3(x, y + p.At.Y, z);
                p.Turn += MapTurn;
            }
            foreach (var l in Lights)
            {
                var (x, z) = At(l.At.X, l.At.Z);
                l.At = new Vector3(x, (l.On.Length > 0 ? floors[l.On] : Floor("light " + l.Name, x, z)) + l.At.Y, z);
            }
            foreach (var s in Sounds) { var (x, z) = At(s.At.X, s.At.Z); s.At = new Vector3(x, Floor("sound " + s.Name, x, z) + s.At.Y, z); }
            foreach (var p in Places) { (p.X, p.Z) = At(p.X, p.Z); p.Y += Floor("place " + p.Name, p.X, p.Z); p.Facing = (p.Facing + MapTurn + 720) % 360; }
            foreach (var t in Triggers.Where(t => t.On != "beaten")) { (t.X, t.Z) = At(t.X, t.Z); t.Y += Floor("trigger " + t.Id, t.X, t.Z); }
            foreach (var c in Closed) { (c.X, c.Z) = At(c.X, c.Z); c.Turn += MapTurn; }
        }

        void AddState(RoomState s) => States.Add(s);

        void Unique(string what, IEnumerable<string> names)
        {
            foreach (var g in names.GroupBy(n => n).Where(g => g.Count() > 1)) Bad(what + " \"" + g.Key + "\" is there " + g.Count() + " times");
        }

        RoomPiece Piece(JsonValue p, string story)
        {
            string id = Id(p, "id", "piece"), where = "piece " + id;
            Fields(p, where, "id", "game", "item", "glb", "x", "y", "z", "turn", "scale", "blocks", "when", "on");
            if (new[] { "game", "item", "glb" }.Count(k => p[k].Exists) != 1) Bad(where + ": exactly one of \"game\", \"item\", \"glb\"");
            var piece = new RoomPiece
            {
                Id = id, Story = story, On = Text(p, "on", where, ""), At = At(p, where), Turn = Num(p, "turn", where, 0, -360, 360), Scale = Num(p, "scale", where, 1, 0.4f, 2.5f), When = When(p, where),
                Blocks = Text(p, "blocks", where, story.Length > 0 ? "none" : "box", "none", "box", "mesh"),
            };
            if (p["game"].Exists) piece.Game = Text(p, "game", where);
            if (p["item"].Exists) piece.Item = (int)Num(p, "item", where, null, 1, 9999999);
            if (p["glb"].Exists) piece.Glb = Local(p, "glb", where);
            if (piece.Blocks == "mesh" && piece.Glb.Length == 0) Bad(where + ": \"mesh\" is only for a \"glb\" piece");
            return piece;
        }

        void Story(JsonValue s)
        {
            string name = s["name"].Text(""), where = "story " + name;
            Fields(s, where, "name", "place", "steps");
            string place = Text(s, "place", where);
            var state = States.Find(x => x.Name == name);
            int last = state == null ? 0 : state.Values.Length - 1;
            var from = new List<(RoomPiece Piece, int Step)>();
            var until = new Dictionary<string, int>();
            foreach (var step in s["steps"].Items())
            {
                Fields(step, where + " step", "step", "pieces", "hide");
                int n = (int)Num(step, "step", where, null, 0, 99);
                foreach (var p in step["pieces"].Items()) from.Add((Piece(p, name), n));
                foreach (var h in step["hide"].Items()) until[h.Text("")] = n;
            }
            if (last == 0) Bad(where + ": \"steps\" must go beyond step 0");
            foreach (var h in until) if (from.All(p => p.Piece.Id != h.Key)) Bad(where + ": hides \"" + h.Key + "\", which is not a piece of this story");
            foreach (var (piece, n) in from)
            {
                int end = until.TryGetValue(piece.Id, out int u) ? u - 1 : last;
                if (end < n) { Bad(where + ": \"" + piece.Id + "\" is hidden before it is shown"); continue; }
                string own = name + "=" + string.Join("|", Enumerable.Range(n, end - n + 1).Select(i => i.ToString(CultureInfo.InvariantCulture)));
                piece.When = RoomWhen.Parse(piece.When.IsAlways ? own : piece.When + "&" + own);
                Pieces.Add(piece);
            }
            _storyPlaces.Add((where, place));
        }

        readonly List<(string Where, string Place)> _storyPlaces = new List<(string, string)>();
        /// <summary>Stories whose place is not in the list.</summary>
        public IEnumerable<string> StoriesWithoutPlace() => _storyPlaces.Where(s => Places.All(p => p.Name != s.Place)).Select(s => s.Where + ": there is no place \"" + s.Place + "\"");

        RoomTrigger Trigger(JsonValue t)
        {
            string id = Id(t, "id", "trigger"), where = "trigger " + id;
            Fields(t, where, "id", "on", "kind", "piece", "x", "y", "z", "radius", "when", "item", "take", "enemies", "set", "go");
            var r = new RoomTrigger { Id = id, On = Text(t, "on", where, "use", "use", "enter", "beaten"), When = When(t, where), Item = Text(t, "item", where, ""), Take = Flag(t, "take", where), Go = Text(t, "go", where, ""), Radius = Num(t, "radius", where, 1.5f, 0.5f, 20) };
            if (r.On != "beaten") { var at = At(t, where); r.X = at.X; r.Y = at.Y; r.Z = at.Z; }
            if (r.On == "use") r.Kind = Text(t, "kind", where, null, "lever", "chest", "dig", "look", "climb", "door");
            if (r.Item.Length > 0 && r.Item != "?" && !Key.IsMatch(r.Item)) Bad(where + ": \"item\" is not a key");
            if (t["piece"].Exists) Clicked[id] = Text(t, "piece", where);
            r.Enemies = t["enemies"].Items().Select(e => e.Text("")).ToArray();
            if ((r.On == "beaten") != (r.Enemies.Length > 0)) Bad(where + ": \"enemies\" belongs to \"beaten\" and only there");
            if (r.On == "beaten" && r.Go.Length > 0) Bad(where + ": \"go\" needs somebody who goes; not for \"beaten\"");
            foreach (string name in t["set"].Names)
            {
                string value = t["set"][name].Text("");
                var state = States.Find(s => s.Name == name);
                if (state == null) { Bad(where + ": sets the state \"" + name + "\", which there is not"); continue; }
                if (value != "+1" && Array.IndexOf(state.Values, value) < 0) { Bad(where + ": state \"" + name + "\" has no value \"" + value + "\""); continue; }
                if (r.On == "beaten" && state.Personal) { Bad(where + ": \"beaten\" cannot set a player's own state"); continue; }
                r.Set.Add((name, value));
            }
            if (r.Set.Count == 0 && r.Go.Length == 0 && r.On == "beaten") Bad(where + " does nothing");
            return r;
        }

        // ---- meshes ----------------------------------------------------------------------------------------------

        /// <summary>Triangles of every node whose own or a parent's name starts with the word, one list a node, x east, y up, z north.
        /// With this z a triangle that faces up in glTF has its corners clockwise from above.</summary>
        public static List<List<(Vector3 A, Vector3 B, Vector3 C)>> Helper(GlbFile glb, string word)
        {
            var all = new List<List<(Vector3, Vector3, Vector3)>>();
            foreach (var n in glb.Nodes)
            {
                if (!n.InScene || n.Mesh < 0 || glb.Up(n, m => IsHelper(m.Name, word)) == null) continue;
                var list = new List<(Vector3, Vector3, Vector3)>();
                foreach (var prim in glb.Json["meshes"][n.Mesh]["primitives"].Items())
                {
                    if (prim["mode"].Int(4) != 4) throw new FormatException(n.Name + ": only triangles");
                    float[] p = glb.Floats(prim["attributes"]["POSITION"].Int(-1), 3);
                    int[] index = prim["indices"].Exists ? glb.Ints(prim["indices"].Int(-1), 1) : Enumerable.Range(0, p.Length / 3).ToArray();
                    Vector3 V(int i) { var v = Vector3.Transform(new Vector3(p[i * 3], p[i * 3 + 1], p[i * 3 + 2]), n.World); return new Vector3(v.X, v.Y, -v.Z); }
                    bool turned = n.World.GetDeterminant() < 0;
                    for (int i = 0; i + 2 < index.Length; i += 3) list.Add(turned ? (V(index[i]), V(index[i + 2]), V(index[i + 1])) : (V(index[i]), V(index[i + 1]), V(index[i + 2])));
                }
                if (list.Count > 0) all.Add(list);
            }
            return all;
        }

        /// <summary>The box round everything of a .glb that is drawn, x to the right of its front, z ahead.</summary>
        public static (Vector3 Lo, Vector3 Hi)? Bounds(GlbFile glb)
        {
            Vector3 lo = new Vector3(float.MaxValue), hi = new Vector3(float.MinValue);
            foreach (var n in glb.Nodes)
            {
                if (!n.InScene || n.Mesh < 0 || glb.Up(n, m => IsHelper(m.Name, "solid")) != null) continue;
                foreach (var prim in glb.Json["meshes"][n.Mesh]["primitives"].Items())
                {
                    float[] p = glb.Floats(prim["attributes"]["POSITION"].Int(-1), 3);
                    for (int i = 0; i + 2 < p.Length; i += 3)
                    {
                        var v = Vector3.Transform(new Vector3(p[i], p[i + 1], p[i + 2]), n.World);
                        v.Z = -v.Z;
                        lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v);
                    }
                }
            }
            return lo.X > hi.X ? ((Vector3, Vector3)?)null : (lo, hi);
        }

        public static bool IsHelper(string node, string word) => node.StartsWith(word, StringComparison.OrdinalIgnoreCase) && (node.Length == word.Length || !char.IsLetter(node[word.Length]));

        /// <summary>From a piece's own frame into the room.</summary>
        public static Vector3 Place(RoomPiece piece, Vector3 v)
        {
            double a = piece.Turn * Math.PI / 180;
            float sin = (float)Math.Sin(a), cos = (float)Math.Cos(a);
            v *= piece.Scale;
            return piece.At + new Vector3(v.X * cos + v.Z * sin, v.Y, v.Z * cos - v.X * sin);
        }

        /// <summary>What the server needs of the room. <paramref name="box"/> gives a piece's bounding box in its own frame (unscaled), or
        /// null when it cannot be known; <paramref name="glb"/> opens a file of this room.</summary>
        public RoomFile Bake(Func<string, GlbFile> glb, Func<RoomPiece, (Vector3 Lo, Vector3 Hi)?> box, List<string> bad)
        {
            var room = new RoomFile { Room = Room, Name = Name, Kind = Kind, Map = Map, MapX = MapX, MapZ = MapZ, Radius = Radius };
            if (IsCamp) room.Blocks.AddRange(Closed);
            else
            {
                var shell = glb(Shell);
                foreach (var part in Helper(shell, "walk")) room.Walk.AddRange(part);
                room.Solids.AddRange(Helper(shell, "solid"));
            }
            room.Places.AddRange(Places); room.States.AddRange(States); room.Triggers.AddRange(Triggers); room.Enemies.AddRange(Enemies);
            foreach (var p in Pieces)
            {
                if (p.Blocks == "none") continue;
                var boxes = new List<(Vector3 Lo, Vector3 Hi)>();
                if (p.Blocks == "mesh")
                {
                    foreach (var part in Helper(glb(p.Glb), "solid"))
                    {
                        var c = part.SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
                        boxes.Add((c.Aggregate(Vector3.Min), c.Aggregate(Vector3.Max)));
                    }
                    if (boxes.Count == 0) bad.Add("piece " + p.Id + ": its .glb has no node \"solid\"");
                }
                else if (box(p) is (Vector3, Vector3) b) boxes.Add(b);
                else bad.Add("piece " + p.Id + ": its size is not known");
                foreach (var (lo, hi) in boxes)
                {
                    // one steps over what is low and walks under what is high
                    if (IsCamp && (p.Lift + hi.Y * p.Scale <= RoomFile.StepUp || p.Lift + lo.Y * p.Scale >= RoomFile.Headroom)) continue;
                    var mid = Place(p, (lo + hi) / 2);
                    room.Blocks.Add(new RoomBlock { Piece = p.Id, X = mid.X, Z = mid.Z, HalfX = (hi.X - lo.X) / 2 * p.Scale, HalfZ = (hi.Z - lo.Z) / 2 * p.Scale, Turn = p.Turn, Bottom = p.At.Y + lo.Y * p.Scale, Top = p.At.Y + hi.Y * p.Scale, When = p.When });
                }
            }
            return room;
        }
    }
}
