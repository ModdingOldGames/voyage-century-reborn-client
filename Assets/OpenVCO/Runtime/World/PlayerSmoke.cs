using System.Collections.Generic;
using OpenVCO.Client.World;
using OpenVCO.Formats.Actors;
using OpenVCO.ItemModels;
using OpenVCO.World.Town;
using UnityEngine;
using Rig = OpenVCO.World.Town.TownLife.PoseRig;

namespace OpenVCO.World
{
    /// <summary>
    /// The "Smoke" emote of players and bots (server property Smoking, docs/protocol.md; 0 = no, else the pipe): he takes out a pipe, smokes in
    /// calm turns standing or seated, and puts it away when the server says so. The movement is that of the townsfolk (Smoking in OpenVCO.Formats);
    /// it lies over whatever clip or seat pose he has. Weapons and tools are out of the hands meanwhile.
    /// </summary>
    [DefaultExecutionOrder(150)]   // after the clips and the seats (TownLifeLate), before a character pack copies the pose (PackAvatar)
    public sealed class PlayerSmoke : MonoBehaviour
    {
        public const string Property = "Smoking", Emote = "smoke";
        static readonly string[] Pipes = { "pipe-bent", "pipe-straight", "chibouk", "kiseru", "pipe-carved" };
        const float TakeOut = 1.1f, PutAway = .7f, Hurry = .28f, Settle = .4f;

        readonly TobaccoSmoke.Plume _plume = new TobaccoSmoke.Plume();
        EntityView _view;
        ActorAnimator _for;
        Rig _rig;
        System.Numerics.Vector3 _mouth;
        PackAvatar _pack;
        Vector3 _packMouth;
        GameObject _item;
        Transform _glow;
        string _pipe;
        float _held, _since, _pause;
        // of this frame, for the pack
        Vector3 _lips; Smoking.Moment _now; float _weight;

        /// <summary>Is the pipe wanted now? Read by EntityView, which then stands him without his weapon stance.</summary>
        public static bool Wanted(Entity e) => (e.Category == EntityCategory.Self || e.Category == EntityCategory.Player) && e.Int(Property) > 0;

        public static void Ensure(EntityView view)
        {
            if (!view.TryGetComponent<PlayerSmoke>(out var s)) s = view.gameObject.AddComponent<PlayerSmoke>();
            s._view = view; s.enabled = true;
        }

        void OnEnable() { _since = Time.time; _held = 0f; _pause = 6f; }

        void OnDisable()
        {
            Drop();
            if (_for) { _for.KeepHandsFree = false; if (_view && _view.State != "sit") _for.SetHandsFree(false); }
            Bind(null);
        }

        void Drop() { if (_item) Destroy(_item); _item = null; _glow = null; }

        void Bind(ActorAnimator animator)
        {
            if (_pack) _pack.Posed -= OnPack;
            _pack = null; _rig = null; _for = animator;
            if (!animator || _view.BodyData?.Skeleton == null) return;
            var data = _view.BodyData;
            var rig = new Rig(_view.transform, animator, data.Skeleton.Bindposes);
            if (!rig.Ok || !(LipsOf(data) is System.Numerics.Vector3 mouth)) return;
            _rig = rig; _mouth = mouth;
            if (animator.TryGetComponent(out _pack) && _pack.Model)
            {
                _packMouth = PackLips(_pack, animator.Bones[FloorPoses.Head], data.Skeleton.Bindposes[FloorPoses.Head]) ?? Rig.U(mouth);
                _pack.Posed += OnPack;
            }
        }

        void LateUpdate()
        {
            if (!_view || _view.Entity == null) { enabled = false; return; }
            var animator = _view.Animator;
            if (animator != _for) { Drop(); Bind(animator); }
            bool asked = Wanted(_view.Entity), still = _view.State == "stand" || _view.State == "sit";
            if (_rig == null || !animator || !animator.isActiveAndEnabled) { if (!asked) enabled = false; return; }

            bool on = asked && still;
            // away in a hurry when his arms are wanted for something else
            _held = Mathf.MoveTowards(_held, on ? 1f : 0f, Time.deltaTime / (on ? TakeOut : still ? PutAway : Hurry));
            if (_held <= 0f)
            {
                if (!asked) { enabled = false; return; }
                _since = Time.time; animator.KeepHandsFree = false; Drop();
                return;
            }
            animator.KeepHandsFree = true; animator.SetHandsFree(true);
            if (!_item)
            {
                _pipe = Pipes[Mathf.Clamp(_view.Entity.Int(Property), 1, Pipes.Length) - 1];
                _item = TownProps.Make(_pipe, transform);
            }
            // the first draw soon after the pipe is out, then a turn and a pause of its own length each time
            float t = Time.time - _since - TakeOut - Settle;
            if (t > Smoking.Turn + _pause) { _since += Smoking.Turn + _pause; _pause = Random.Range(5f, 10f); t = Time.time - _since - TakeOut - Settle; }
            _now = on ? Smoking.At(t) : default;
            _weight = Mathf.SmoothStep(0f, 1f, _held);
            var pipe = SmokeProps.Of(_pipe);
            int model = _view.BodyData.Recipe.ObjectId;
            TownLife.HoldSmoke(_rig, animator.Bones, transform, _mouth, HandHolds.FistOf(model), _view.State == "sit", _now, _weight,
                Time.time + _view.Entity.Id % 97 * 1.7f, _item.transform, false, pipe, out _lips);
            _item.transform.localScale = Vector3.one * Mathf.Max(.001f, Mathf.SmoothStep(0f, 1f, _held * 2.2f));
            if (!_pack) Fumes(pipe);
        }

        void Fumes(in SmokeProps.Pipe pipe)
        {
            if (_held < 1f) { if (_glow) _glow.gameObject.SetActive(false); return; }
            var ember = Rig.U(pipe.Ember);
            TobaccoSmoke.Emit(_plume, _item.transform.TransformPoint(ember), _lips, transform.forward, _view.Entity.Id % 2 == 0 ? 24f : -24f, _now, 1f, TownLife.Hour);
            TobaccoSmoke.Glow(ref _glow, _item.transform, ember, .022f, _now.Draw, TownLife.Night || CityWeather.Indoors);
        }

        /// <summary>A character pack has other arms and another face: its hand goes on until the mouthpiece is at its own lips, and the pipe goes with the hand.</summary>
        void OnPack()
        {
            if (!_item || _rig == null || _held <= 0f || !_for || !_pack) return;
            Transform nativeHand = _for.Bones[FloorPoses.RightArm + 2], head = _for.Bones[FloorPoses.Head];
            var bind = _view.BodyData.Skeleton.Bindposes[FloorPoses.Head];
            var lips = _pack.Head.position + (head.TransformPoint(bind.MultiplyVector(_packMouth)) - head.position);
            var off = _pack.Hand.position - nativeHand.position;
            _pack.MoveHand((lips - _lips - off) * (_now.Lift * _weight));
            _item.transform.position += _pack.Hand.position - nativeHand.position;
            _lips = lips;
            Fumes(SmokeProps.Of(_pipe));
        }

        // ---- the mouth ----------------------------------------------------------------------------------------------------------------

        static readonly Dictionary<string, System.Numerics.Vector3?> Known = new Dictionary<string, System.Numerics.Vector3?>();

        /// <summary>The lips from the head bone, measured on the head he wears (Faces.Lips); hats and things in the hand do not count.</summary>
        static System.Numerics.Vector3? LipsOf(Rendering.ActorFactory.ActorData data)
        {
            if (data.Skeleton.Bindposes.Length <= FloorPoses.Head) return null;
            var bone = data.Skeleton.Bindposes[FloorPoses.Head].inverse.GetColumn(3);
            var head = new System.Numerics.Vector3(bone.x, bone.y, bone.z);
            var corners = new List<System.Numerics.Vector3>();
            var key = new System.Text.StringBuilder();
            foreach (var part in data.Parts)
                if (Face(part) && part.Mesh.bounds.max.y > head.Y) key.Append(part.Mesh.GetInstanceID()).Append(' ');
            if (Known.TryGetValue(key.ToString(), out var known)) return known;
            foreach (var part in data.Parts)
                if (Face(part) && part.Mesh.bounds.max.y > head.Y) Add(corners, part.Mesh.vertices, part.Mesh.triangles, v => new System.Numerics.Vector3(v.x, v.y, v.z), head.Y - .17f);
            return Known[key.ToString()] = Faces.Lips(corners, head) is System.Numerics.Vector3 lips ? lips - head : (System.Numerics.Vector3?)null;
        }

        static bool Face(Rendering.ActorFactory.PartData part)
            => part.Mesh && !part.IsHandItem && (part.Part.Source ?? "").Replace('\\', '/').IndexOf("/hat/", System.StringComparison.OrdinalIgnoreCase) < 0;

        static void Add(List<System.Numerics.Vector3> to, Vector3[] v, int[] t, System.Func<Vector3, System.Numerics.Vector3> at, float over)
        {
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                System.Numerics.Vector3 a = at(v[t[i]]), b = at(v[t[i + 1]]), c = at(v[t[i + 2]]);
                if (a.Y > over && b.Y > over && c.Y > over) { to.Add(a); to.Add(b); to.Add(c); }
            }
        }

        static readonly Dictionary<string, Vector3?> PackKnown = new Dictionary<string, Vector3?>();

        /// <summary>The same on a pack's own head: from its head joint, turned back into the space of the figure at rest.</summary>
        static Vector3? PackLips(PackAvatar pack, Transform nativeHead, Matrix4x4 bind)
        {
            if (PackKnown.TryGetValue(pack.Pack.Id, out var known)) return known;
            var turn = bind.inverse * nativeHead.worldToLocalMatrix;
            var origin = pack.Head.position;
            var corners = new List<System.Numerics.Vector3>();
            var mesh = new Mesh();
            foreach (var r in pack.Model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!r.enabled || !r.sharedMesh || !r.sharedMesh.isReadable || !r.name.EndsWith(" head", System.StringComparison.OrdinalIgnoreCase)) continue;
                r.BakeMesh(mesh, true);
                var place = r.transform.localToWorldMatrix;
                Add(corners, mesh.vertices, mesh.triangles, v => Rig.N(turn.MultiplyVector(place.MultiplyPoint3x4(v) - origin)), -.17f);
            }
            Destroy(mesh);
            var found = Faces.Lips(corners, System.Numerics.Vector3.Zero);
            return PackKnown[pack.Pack.Id] = found.HasValue ? Rig.U(found.Value) : (Vector3?)null;
        }
    }
}
