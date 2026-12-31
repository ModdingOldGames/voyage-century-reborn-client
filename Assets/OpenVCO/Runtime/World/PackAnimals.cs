using System.Collections.Generic;
using OpenVCO.Client;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// Whose pack animal walks here (server ClientSession.PackTrain: "scPackShow" and "scPackHide" with the owner's object id), and
    /// which of them are drawn: the player's own and the nearest few of the others.
    /// </summary>
    public sealed class PackAnimals : MonoBehaviour
    {
        /// <summary>Animals of others drawn at once, and how near they must be (m).</summary>
        public const int MostOthers = 8;
        public const float Near = 40f;

        public sealed class Animal
        {
            public string Kind, Name;
            public int[] Grades;
            /// <summary>Where it stands of its own accord, x y z and degrees (at a stop of an expedition); null = it walks behind its owner.</summary>
            public Vector4? Stand;
            public PackAnimalView View;
            internal float Distance;
        }

        public static PackAnimals Instance { get; private set; }
        public readonly Dictionary<int, Animal> All = new Dictionary<int, Animal>();
        readonly List<Animal> _sorted = new List<Animal>();
        float _next;

        public static PackAnimals Ensure()
        {
            if (Instance) return Instance;
            var go = new GameObject("Pack animals");
            DontDestroyOnLoad(go);
            return Instance = go.AddComponent<PackAnimals>();
        }

        /// <summary>OVR331 to OVR342: three places by three, in the order of the grades (data/game/pack-animals.json).</summary>
        public static int Grade(string article, int place)
            => article != null && article.StartsWith("OVR") && int.TryParse(article.Substring(3), out int n) && n >= 331 && n <= 342 && (n - 331) % 3 == place ? (n - 331) / 3 + 1 : 0;

        public void OnScript(ScriptMessage m)
        {
            if (m.Command == "scPackHide") { Remove(m.ObjectId); return; }
            if (m.Command != "scPackShow") return;
            var f = m.Text.Split('\b');
            if (f.Length < 6 || f[1].Length == 0) return;
            var grades = new[] { Grade(f[3], 0), Grade(f[4], 1), Grade(f[5], 2) };
            if (!All.TryGetValue(m.ObjectId, out var a)) All[m.ObjectId] = a = new Animal();
            bool other = a.Kind != f[1] || a.Grades == null || !System.Linq.Enumerable.SequenceEqual(a.Grades, grades);
            (a.Kind, a.Name, a.Grades) = (f[1], f[2], grades);
            a.Stand = f.Length > 6 ? Place(f[6]) : null;
            if (other && a.View) a.View.Dress(a);
            _next = 0f;
        }

        static Vector4? Place(string words)
        {
            var w = words.Split(',');
            var at = new Vector4();
            if (w.Length != 4) return null;
            for (int i = 0; i < 4; i++)
                if (!float.TryParse(w[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float n)) return null;
                else at[i] = n;
            return at;
        }

        void Remove(int owner)
        {
            if (!All.TryGetValue(owner, out var a)) return;
            if (a.View) Destroy(a.View.gameObject);
            All.Remove(owner);
        }

        public void Clear()
        {
            foreach (var a in All.Values) if (a.View) Destroy(a.View.gameObject);
            All.Clear();
        }

        public void OwnerGone(int id) { if (id != ProtocolConstants.SelfObjectId) Remove(id); }

        void Update()
        {
            if (All.Count == 0 || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.5f;
            var world = Game.WorldController.Instance;
            if (!world || world.Loading) return;
            var me = world.ViewOf(ProtocolConstants.SelfObjectId);
            if (!me) return;
            _sorted.Clear();
            foreach (var pair in All)
            {
                var owner = world.ViewOf(pair.Key);
                bool own = pair.Key == ProtocolConstants.SelfObjectId;
                pair.Value.Distance = !owner || owner.IsShip ? float.MaxValue : own ? -1f : (owner.transform.position - me.transform.position).magnitude;
                _sorted.Add(pair.Value);
            }
            _sorted.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            int drawn = 0;
            foreach (var a in _sorted)
            {
                // one that is drawn stays a little longer than it takes to come in: no flicker at the edge
                bool draw = a.Distance < 0f || (a.Distance < (a.View ? Near + 5f : Near) && drawn++ < MostOthers);
                if (!draw) { if (a.View) Destroy(a.View.gameObject); a.View = null; continue; }
                if (a.View) continue;
                foreach (var pair in All) if (pair.Value == a) a.View = PackAnimalView.Create(world.ViewOf(pair.Key), a);
            }
        }

        /// <summary>QA, on this screen only: "look kind saddle sides roll" shows the player's own animal so; "crowd n" gives the
        /// nearest n people one each.</summary>
        public string Pretend(string words)
        {
            var w = words.Split(' ');
            var world = Game.WorldController.Instance;
            if (w[0] == "look" && w.Length == 5)
            {
                if (!All.TryGetValue(ProtocolConstants.SelfObjectId, out var a)) All[ProtocolConstants.SelfObjectId] = a = new Animal { Name = "" };
                (a.Kind, a.Grades) = (w[1], new[] { int.Parse(w[2]), int.Parse(w[3]), int.Parse(w[4]) });
                if (a.View) a.View.Dress(a);
                _next = 0f;
                return "ok";
            }
            if (w[0] != "crowd" || !world || world.ViewOf(ProtocolConstants.SelfObjectId) is not { } me) return "look kind saddle sides roll | crowd n";
            var near = new List<EntityView>();
            foreach (var v in world.Views.Values) if (v && !v.IsSelf && !v.IsShip && v.Entity.Category == global::OpenVCO.Client.World.EntityCategory.Player) near.Add(v);
            near.Sort((a, b) => (a.transform.position - me.transform.position).sqrMagnitude.CompareTo((b.transform.position - me.transform.position).sqrMagnitude));
            int given = 0;
            for (; given < near.Count && given < int.Parse(w[1]); given++)
                All[near[given].Entity.Id] = new Animal { Kind = new[] { "donkey", "mule", "horse" }[given % 3], Name = "", Grades = new[] { given % 4 + 1, given % 4 + 1, given % 4 + 1 } };
            _next = 0f;
            return "given " + given + " of " + near.Count;
        }

        public string Describe()
        {
            var lines = new List<string>();
            foreach (var pair in All)
                lines.Add($"{pair.Key} {pair.Value.Kind} '{pair.Value.Name}' {string.Join(",", pair.Value.Grades)} {(pair.Value.View ? pair.Value.View.Describe() : "not drawn")}");
            return lines.Count == 0 ? "none" : string.Join("\n", lines);
        }
    }

    /// <summary>One pack animal on its way behind its owner (<see cref="PackTrail"/>).</summary>
    public sealed class PackAnimalView : MonoBehaviour
    {
        static readonly RaycastHit[] Hits = new RaycastHit[16];

        EntityView _owner;
        PackTrail _trail;
        PackAnimals.Animal _animal;
        PackBody _body = new PackBody();
        bool _stood;
        GameObject _model;
        ActorAnimator _anim;
        CreatureIdle _idle;
        string _state = "", _forced;
        int _build;
        /// <summary>Milliseconds the ways of all animals took in the last frame (QA).</summary>
        public static float Cost;
        /// <summary>m/s from which it gallops, and below which it trots again.</summary>
        const float GallopFrom = 6.5f, GallopTo = 5.8f;
        /// <summary>Seconds in which one that lies is on its feet when its owner leaves.</summary>
        const float QuickRise = 0.9f;
        static int _costFrame;

        public PackTrail Trail => _trail;

        public static PackAnimalView Create(EntityView owner, PackAnimals.Animal animal)
        {
            if (!owner) return null;
            var go = new GameObject("Pack animal of " + owner.Entity.Id);
            var v = go.AddComponent<PackAnimalView>();
            (v._owner, v._animal) = (owner, animal);
            v._trail = new PackTrail();
            v.Dress(animal);
            return v;
        }

        public async void Dress(PackAnimals.Animal animal)
        {
            int build = ++_build;
            ActorFactory.ActorData data = null;
            PackBody body = null;
            try
            {
                data = await ActorFactory.Instance.GetPackAnimalAsync(animal.Kind, animal.Grades);
                body = await ActorFactory.Instance.PackBodyAsync(animal.Kind);
            }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO] pack animal " + animal.Kind + ": " + e.Message); }
            if (this == null || build != _build || data == null || body == null || !data.Drawable) return;
            if (_model) Destroy(_model);
            _model = ActorFactory.Instance.Instantiate(data, transform);
            _body = _trail.Body = body;
            Seat(_model, body);
            _anim = _model.GetComponent<ActorAnimator>();
            _state = "";
            if (_anim == null) return;
            _anim.Curve = true;
            _idle = Idle(_anim, ActorPoints.Attach(_model, data), _owner ? _owner.Entity.Id : 1, body);
        }

        /// <summary>Its size, and its middle over the place where it stands.</summary>
        internal static void Seat(GameObject model, PackBody body)
        {
            model.transform.localScale *= body.Scale;
            model.transform.localPosition += Vector3.back * body.Ahead;
        }

        /// <summary>What it does while it stands; one without clips for that turns its head.</summary>
        internal static CreatureIdle Idle(ActorAnimator anim, ActorPoints points, int id, PackBody body)
        {
            var idle = new CreatureIdle(anim, points, id, body.Own);
            if (body.Head > 0 && !anim.HasClip("standing0_1") && !anim.HasClip("lookaround0") && !anim.HasClip("nod0_2")) anim.HeadBone = body.Head;
            return idle;
        }

        /// <summary>Whether an animal can stand here: walkable ground about as high as the owner's steps, and nothing between.</summary>
        static bool Room(float x, ref float y, float z)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(x, y + 1.6f, z), Vector3.down, Hits, 3.2f);
            float best = float.MaxValue, height = y;
            for (int i = 0; i < n; i++)
            {
                if (Hits[i].collider.isTrigger || Hits[i].distance >= best) continue;
                if (Hits[i].collider.GetComponent<WalkSurface>() == null) continue;
                best = Hits[i].distance;
                height = Hits[i].point.y;
            }
            if (best == float.MaxValue || Mathf.Abs(height - y) > 0.9f) return false;
            y = height;
            return true;
        }

        void LateUpdate()
        {
            if (!_owner) return; // its owner went out of sight: PackAnimals takes it away with him
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_animal.Stand is { } stand)
            {
                float y = stand.y;
                if (!_stood) Room(stand.x, ref y, stand.z);
                else y = transform.position.y;
                if (!_stood) { _trail = new PackTrail { Body = _body }; transform.SetPositionAndRotation(new Vector3(stand.x, y, stand.z), Quaternion.Euler(0f, stand.w, 0f)); }
                _stood = new Vector2(transform.position.x - stand.x, transform.position.z - stand.z).sqrMagnitude < 0.0001f;
                Animate();
                return;
            }
            _stood = false;
            var at = _owner.transform.position;
            var look = _owner.transform.forward;
            _trail.Held = _idle != null && _idle.Down;
            _trail.Step(at.x, at.y, at.z, look.x, look.z, Room, Time.deltaTime);
            if (_trail.Held && _trail.Wants) _idle.Rise(QuickRise);
            transform.SetPositionAndRotation(new Vector3(_trail.X, _trail.Y, _trail.Z), Quaternion.Euler(0f, Mathf.Atan2(_trail.DirX, _trail.DirZ) * Mathf.Rad2Deg, 0f));
            Animate();
            if (_costFrame != Time.frameCount) { Cost = 0f; _costFrame = Time.frameCount; }
            Cost += (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000f / System.Diagnostics.Stopwatch.Frequency;
        }

        void Animate()
        {
            if (_anim == null || _forced != null) return;
            // it trots behind an owner who runs, and gallops only behind a very fast one
            bool gallop = _trail.Speed > (_state == "run" ? GallopTo : GallopFrom);
            string state = !_trail.Moving ? "stand" : !_trail.Running ? "walk" : gallop ? "run" : "trot";
            if (state != _state)
            {
                _idle?.Stop();
                // clips of one step: the next goes on where this one is
                float step = _body.Own && state != "stand" && _state.Length > 0 && _state != "stand" ? _anim.Phase : -1f;
                _state = state;
                if (state == "run") _anim.Play(true, "running0", "walking0");
                else if (state == "trot") _anim.Play(true, PackGait.Clip, "running0");
                else if (state == "walk") _anim.Play(true, "walking0", "running0");
                else _anim.Play(true, "standing0");
                if (step >= 0f) _anim.StartAt(step);
            }
            if (state == "stand") _idle?.Stand(0, -100f);
            else _anim.Stride(_trail.Speed / _model.transform.localScale.y);
        }

        /// <summary>QA: one clip of its rig instead of its walk ("" goes back).</summary>
        public string Force(string clip)
        {
            _forced = string.IsNullOrEmpty(clip) ? null : clip;
            _state = "";
            if (_anim == null) return "no model";
            if (_forced != null) { _idle?.Stop(); return _anim.HasClip(clip) ? _anim.Play(!clip.StartsWith("die"), clip) : "no clip " + clip; }
            return "ok";
        }

        public string Describe() => _animal.Stand != null ? System.FormattableString.Invariant($"stands at {transform.position.x:0.0} {transform.position.y:0.00} {transform.position.z:0.0} {transform.eulerAngles.y:0}") + (_model ? "" : " no model") : System.FormattableString.Invariant($"at {_trail.X:0.0} {_trail.Y:0.00} {_trail.Z:0.0} {(_model ? _state : "no model")} {_trail.Speed:0.0} m/s{(_anim ? $", clip {_anim.CurrentClip} x{_anim.CurrentPace:0.00}" : "")}, owner {(_owner ? (new Vector2(_owner.transform.position.x, _owner.transform.position.z) - new Vector2(_trail.X, _trail.Z)).magnitude : -1f):0.0} m");
    }
}
