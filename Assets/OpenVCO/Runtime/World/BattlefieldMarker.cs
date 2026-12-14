using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Models;
using OpenVCO.Rendering;
using UnityEngine;

namespace OpenVCO.World
{
    public static partial class ObjectEffects
    {
        // 0.70 ini/objects/6011999.ini. The two vessels have different pivots, even though
        // their six GM sections share a file. Rendering the raw GM superimposes the hulls.
        sealed class BattleArt
        {
            public readonly VcoAssets Assets = VcoAssets.Instance;
            public readonly List<(Mesh Mesh, Material[] Materials, Motive Track)> Ships = new();
            public GmLabel[] Smoke = Array.Empty<GmLabel>();

            public void Load()
            {
                var loc = Assets.Locator;
                string file = loc.FindModel("object/6011099.gm");
                if (file == null) return;
                var tracks = Motive.Read("6011099", true);
                if (tracks.Count != 2 || tracks.Exists(t => t.Nodes == null)) return;
                var gm = GmModel.Load(file);
                var sections = gm.Objects;
                // The TSX trailer maps each group of three (hull, flag, sail) to one node.
                if (sections.Length != 6) return;
                var folders = new[] { "object", "object/flags/2900001", "object/sails/0" };
                var alpha = ActorFactory.Instance.TechniqueAlpha(2);
                for (int i = 0; i < tracks.Count; i++)
                {
                    gm.Objects = new GmObject[3];
                    Array.Copy(sections, i * 3, gm.Objects, 0, 3);
                    var mesh = VcoAssets.BuildMesh(gm, "6011099/" + i, out var indices, false);
                    var track = tracks[i];
                    var vertices = mesh.vertices;
                    var normals = mesh.normals;
                    // ReadNodeTracks separates the rest translation from the basis.
                    for (int v = 0; v < vertices.Length; v++)
                    {
                        vertices[v] = track.Apply(vertices[v]);
                        normals[v] = track.Apply(normals[v]).normalized;
                    }
                    mesh.vertices = vertices;
                    mesh.normals = normals;
                    mesh.RecalculateBounds();
                    var mats = new Material[indices.Length];
                    for (int j = 0; j < indices.Length; j++)
                    {
                        string texture = gm.Textures[gm.Materials[indices[j]].DiffuseTexture];
                        string path = loc.FindTexture(texture, folders);
                        if (path == null) throw new FileNotFoundException("Missing battlefield texture " + texture);
                        mats[j] = Assets.ActorMaterial(path, 1.1f, alpha.Opaque, alpha.Cutoff);
                    }
                    Ships.Add((mesh, mats, track));
                }
                // The hidden second GM carries the four original gongfire emitters.
                string labels = loc.FindModel("object/6011099_1.gm");
                if (labels != null) Smoke = GmModel.Load(labels).Labels;
            }
        }

        static BattleArt _battleArt;

        public static GameObject BattlefieldMarker(Transform parent)
        {
            if (_battleArt == null || _battleArt.Assets != VcoAssets.Instance)
            {
                _battleArt = new BattleArt();
                try { _battleArt.Load(); }
                catch (Exception ex) { Debug.LogWarning("[OpenVCO] Battlefield marker: " + ex.Message); }
            }
            if (_battleArt.Ships.Count != 2) return null;
            var root = new GameObject("Battlefield 6011999");
            root.transform.SetParent(parent, false);
            float phase = UnityEngine.Random.value * _battleArt.Ships[0].Track.Frames;
            foreach (var ship in _battleArt.Ships)
            {
                var go = new GameObject(ship.Mesh.name);
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = ship.Mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = ship.Materials;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var motion = go.AddComponent<NodeTracks>();
                motion.Track = ship.Track;
                motion.Phase = phase;
                motion.Apply((Time.time * ship.Track.Rate + phase) % ship.Track.Frames);
            }
            if (_battleArt.Smoke.Length > 0)
            {
                var smoke = root.AddComponent<BattleSmoke>();
                smoke.Labels = _battleArt.Smoke;
                smoke.Period = _battleArt.Ships[0].Track.Seconds;
            }
            return root;
        }

        sealed class BattleSmoke : MonoBehaviour
        {
            public GmLabel[] Labels;
            public float Period;
            float _next;
            bool _left;

            void Update()
            {
                if (Time.time < _next) return;
                _next = Time.time + Period * 0.5f; // estimated alternating cadence
                _left = !_left;
                foreach (var label in Labels)
                {
                    var p = label.Position;
                    if ((p.X < 0f) != _left || label.Group != "particles") continue;
                    var m = label.Matrix;
                    var dir = transform.TransformDirection(new Vector3(m.M21, m.M22, m.M23));
                    ParticleFx.Spawn(label.Name, transform.TransformPoint(p.X, p.Y, p.Z),
                        Quaternion.FromToRotation(Vector3.up, dir), 0.55f, transform, 0.12f);
                }
            }
        }
    }
}
