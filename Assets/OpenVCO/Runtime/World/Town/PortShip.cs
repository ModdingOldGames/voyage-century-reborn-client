using System.Globalization;
using System.IO;
using OpenVCO.Game;
using OpenVCO.Protocol;
using OpenVCO.Rendering;
using OpenVCO.UI;
using UnityEngine;

namespace OpenVCO.World.Town
{
    /// <summary>
    /// The player's own flagship lying at anchor in the harbour of the port he is in (OpenVCO addition, rc8): the model of
    /// the ship he has when the scene loads (fleet view slot 1: ShipModel with its masts, sail cloth, colour, level and
    /// fittings, rebuild looks included), built by <see cref="ShipFactory"/> from the 0.70 install like the ships at sea and
    /// riding the harbour waves with the sea-battle motion (<see cref="ShipView"/>: Storm ShipRocking heave, pitch and roll).
    /// Where it lies comes from <see cref="PortShipBerths"/> (per scene, cleared against the scenery for the largest hull);
    /// ports without a berth, and cities with no water, show nothing.
    /// Built when the scene loads and again whenever her look changes in port (figurehead, armour, dye, rebuild, another
    /// flagship), as the ship at sea does. Purely cosmetic: no colliders (clicks, pathing and the camera pass it), not on the minimap,
    /// not an entity; hidden while the player is at sea or has no ship.
    /// </summary>
    public sealed class PortShip : MonoBehaviour
    {
        public static PortShip Instance { get; private set; }

        /// <summary>QA: a ship model drawn instead of the player's (0 = the player's own); see the portship.txt commands.</summary>
        public static int QaModel;

        int _scene;
        Transform _sceneRoot;
        PortShipBerths.Berth _berth;
        bool _pending;
        float _enteredAt;
        GameObject _berthGo;
        ShipView _view;
        float _phase;
        string _look = "";
        float _nextLook;

        /// <summary>Seconds to wait for the fleet view after a scene load (first login: it may follow the scene).</summary>
        const float FleetWait = 10f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (Instance != null) return;
            var go = new GameObject("[OpenVCO PortShip]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<PortShip>();
        }

        /// <summary>Called by WorldController once a scene is built (before the reveal): spawns the ship if the scene has a
        /// berth and the fleet is known, else keeps trying for a few seconds.</summary>
        public static void SceneBuilt(int sceneId, GameObject root)
        {
            if (Instance == null) Init();
            Instance.Enter(sceneId, root);
        }

        void Enter(int sceneId, GameObject root)
        {
            Clear();
            _scene = sceneId;
            _sceneRoot = root != null ? root.transform : null;
            _enteredAt = Time.time;
            _pending = _sceneRoot != null && PortShipBerths.Has(sceneId);
            if (_pending && TrySpawn()) _pending = false;
        }

        void Clear()
        {
            if (_berthGo != null) Destroy(_berthGo);
            _berthGo = null;
            _view = null;
            _look = "";
            _pending = false;
        }

        void Update()
        {
            QaPoll();
            if (_pending)
            {
                if (_sceneRoot == null || Time.time - _enteredAt > FleetWait) _pending = false;
                else if (TrySpawn()) _pending = false;
            }
            if (!_pending && _sceneRoot != null && Time.time >= _nextLook)
            {
                _nextLook = Time.time + 1f;
                if (QaModel == 0 && !WorldController.SelfAtSea && LookChanged())
                {
                    var root = _sceneRoot;
                    Clear();
                    _sceneRoot = root;
                    _pending = !TrySpawn();
                    _enteredAt = Time.time;
                }
            }
            if (_berthGo == null) return;
            // at sea (a sea scene keeps no port berth, but a fast scene change can leave one frame): never drawn
            bool show = !WorldController.SelfAtSea;
            if (_berthGo.activeSelf != show) _berthGo.SetActive(show);
            if (!show || _berth.Sea) return;
            // a city's still water mesh has no waves to ride: a slow, small swell instead
            _phase += Time.deltaTime;
            _berthGo.transform.SetPositionAndRotation(
                new Vector3(_berth.X, _berth.Water + Mathf.Sin(_phase * 0.7f) * 0.05f, _berth.Z),
                Quaternion.Euler(Mathf.Sin(_phase * 0.45f) * 0.4f, _berth.Yaw, Mathf.Sin(_phase * 0.6f + 1f) * 0.8f));
        }

        /// <summary>The flagship looks other than the one drawn, and her model is ready to be built.</summary>
        bool LookChanged()
        {
            if (_look.Length == 0) return false; // nothing built here yet: no berth in this scene, or no ship known
            var item = UiData.Item(ViewId.Ship, 1);
            int model = item == null ? 0 : UiText.Int(item, "ShipModel", UiText.Int(item, "Model"));
            if (!ShipFactory.IsShipModel(model)) return false;
            System.Func<string, int?> prop = n => item.ContainsKey(n) ? UiText.Int(item, n) : QaProp(model, n);
            return ShipFactory.Key(model, prop) != _look && ShipFactory.Ready(model, prop);
        }

        /// <summary>Builds the ship once the fleet view is known. True when done (built, or nothing to show).</summary>
        bool TrySpawn()
        {
            var client = UiData.Client;
            if (client == null) return false;
            if (WorldController.SelfAtSea) return true;
            var view = UiData.View(ViewId.Ship);
            var item = UiData.Item(ViewId.Ship, 1);
            if (item == null && QaModel == 0) return view != null; // a fleet view without a flagship: no ship
            int model = QaModel != 0 ? QaModel : UiText.Int(item, "ShipModel", UiText.Int(item, "Model"));
            if (!ShipFactory.IsShipModel(model)) return true;
            System.Func<string, int?> prop = n => item != null && QaModel == 0 && item.ContainsKey(n) ? UiText.Int(item, n) : QaProp(model, n);
            if (!ShipFactory.Ready(model, prop)) return false; // our own model, still being read
            _look = ShipFactory.Key(model, prop);
            GameObject ship;
            try { ship = ShipFactory.Instantiate(model, prop, null); }
            catch (System.Exception e) { Debug.LogWarning("[OpenVCO] port ship " + model + ": " + e.Message); return true; }
            if (ship == null) return true;
            var info = ship.GetComponent<ShipModel>();
            // the berth of the ship's size class (drawn length, bowsprit to stern)
            float length = PortShipBerths.ShipSpaceBounds(ship).size.z * PortShipBerths.Scale;
            if (!PortShipBerths.TryGet(_scene, length, out _berth))
            {
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[OpenVCO] port ship: {0} ({1:0.0} m) has no berth in scene {2}, not shown", model, length, _scene));
                Destroy(ship);
                return true;
            }
            foreach (var c in ship.GetComponentsInChildren<Collider>(true)) Destroy(c);
            _berthGo = new GameObject("port ship berth");
            _berthGo.transform.SetParent(_sceneRoot, false);
            _berthGo.transform.SetPositionAndRotation(new Vector3(_berth.X, _berth.Sea ? 0f : _berth.Water, _berth.Z), Quaternion.Euler(0f, _berth.Yaw, 0f));
            var root = new GameObject("port ship " + model).transform;
            root.SetParent(_berthGo.transform, false);
            root.localScale = Vector3.one * PortShipBerths.Scale;
            _view = ShipView.Attach(root, ship);
            // no sea stance on a ship at anchor (ShipStrategyFx looks for an EntityView every frame)
            if (root.TryGetComponent<ShipStrategyFx>(out var stance)) Destroy(stance);
            // at anchor: no wake, spray or splash band (ShipView keeps them off at rest; the band too)
            if (info != null && info.Seafoam != null) info.Seafoam.enabled = false;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[OpenVCO] port ship: {0} ({1:0.0} m) at anchor in scene {2} ({3:0.0}, {4:0.0}) heading {5:0}", model, length, _scene, _berth.X, _berth.Z, _berth.Yaw));
            return true;
        }

        /// <summary>QA ships: the shipyard masts (2211 + step + hull number) and a plain sail.</summary>
        static int? QaProp(int model, string name)
        {
            foreach (var r in PortShipBerths.PlayerShips)
                if (r[0] == model)
                    switch (name)
                    {
                        case "S/MastFront": return r[1];
                        case "S/MastMiddle": return r[2];
                        case "S/MastBack": return r[3];
                    }
            switch (name)
            {
                case "S/SailTex": return 2900000;
                case "RatioSailHP": return 100;
                case "S/Level": return 0;
                default: return null;
            }
        }

        // ---- QA: Temp/openvco-agent/portship.txt (Editor) - "model <id>|0", "respawn", "at <x> <z> <yaw>", "info"; reply in portship-reply.txt ----

        float _qaNext;

        void QaPoll()
        {
            if (!Application.isEditor || Time.unscaledTime < _qaNext) return;
            _qaNext = Time.unscaledTime + 0.5f;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "openvco-agent");
            string path = Path.Combine(dir, "portship.txt");
            if (!File.Exists(path)) return;
            string line;
            try { line = File.ReadAllText(path).Trim(); File.Delete(path); }
            catch (IOException) { return; }
            string reply;
            var p = line.Split(' ');
            switch (p[0])
            {
                case "model":
                    QaModel = p.Length > 1 ? int.Parse(p[1], CultureInfo.InvariantCulture) : 0;
                    Respawn();
                    reply = Info();
                    break;
                case "respawn": Respawn(); reply = Info(); break;
                case "at": // "at <x> <z> <yaw>": tries another berth for the ship shown (not kept)
                    if (_berthGo != null && p.Length > 3)
                        _berthGo.transform.SetPositionAndRotation(
                            new Vector3(float.Parse(p[1], CultureInfo.InvariantCulture), _berthGo.transform.position.y, float.Parse(p[2], CultureInfo.InvariantCulture)),
                            Quaternion.Euler(0f, float.Parse(p[3], CultureInfo.InvariantCulture), 0f));
                    reply = Info();
                    break;
                default: reply = Info(); break;
            }
            try { File.WriteAllText(Path.Combine(dir, "portship-reply.txt"), reply); } catch (IOException) { }
        }

        void Respawn()
        {
            if (_sceneRoot == null) return;
            Enter(_scene, _sceneRoot.gameObject);
        }

        string Info()
        {
            if (!PortShipBerths.Has(_scene)) return "scene " + _scene + ": no berth";
            if (_view == null) return "scene " + _scene + ": no ship";
            var m = _view.Model;
            var t = _view.transform;
            var top = t.TransformPoint(new Vector3(0, m != null ? m.Height : 0, 0));
            return string.Format(CultureInfo.InvariantCulture,
                "scene {0}: {1} at {2:0.0} {3:0.0} {4:0.00} yaw {5:0} length {6:0.0} beam {7:0.0} height {8:0.0} top {9:0.0} active {10}",
                _scene, m != null ? m.name : "?", t.position.x, t.position.z, _view.Motion.position.y, t.eulerAngles.y,
                m != null ? m.Length : 0, m != null ? m.Beam : 0, m != null ? m.Height : 0, top.y, _berthGo.activeInHierarchy);
        }
    }
}
