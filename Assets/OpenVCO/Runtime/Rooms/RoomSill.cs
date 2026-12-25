using OpenVCO.Formats.Scenes;
using UnityEngine;

namespace OpenVCO.Rooms
{
    /// <summary>
    /// The way out of a room of our own: a low glow on the door sill, as wide as a door and knee-high. The 0.70 gates (anchor and
    /// light column, the dungeons' swirl) are made for squares and caves and fill a room.
    /// </summary>
    public static class RoomSill
    {
        const float Width = 1.1f, Height = .5f, Depth = .35f;
        static readonly Color Light = new Color(.05f, .34f, .42f); // about half as bright as the gate's column
        static Mesh _mesh;
        static Material _mat;

        /// <summary>Whether the doors of this scene are drawn so.</summary>
        public static bool For(int scene) => RoomFile.IsRoom(scene);

        public static void Attach(Transform door)
        {
            if (!_mat) _mat = MakeMaterial();
            if (!_mesh) _mesh = MakeMesh();
            var go = new GameObject("sill");
            go.transform.SetParent(door, false);
            go.transform.rotation = Quaternion.Euler(0, Facing(door.position), 0);
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>The way one goes through it: what the room says of the exit there.</summary>
        static float Facing(Vector3 at)
        {
            float best = 4f, facing = 0f;
            if (RoomView.Current && RoomView.Current.Model != null)
                foreach (var p in RoomView.Current.Model.File.Places)
                {
                    float d = (p.X - at.x) * (p.X - at.x) + (p.Z - at.z) * (p.Z - at.z);
                    if (d < best && p.Name.StartsWith("exit", System.StringComparison.Ordinal)) { best = d; facing = p.Facing; }
                }
            return facing;
        }

        static Material MakeMaterial()
        {
            var m = new Material(Shader.Find("OpenVCO/Particle")) { name = "door sill", renderQueue = 3100 };
            m.SetTexture("_BaseMap", Texture2D.whiteTexture);
            m.SetFloat("_SrcBlend", 1f); m.SetFloat("_DstBlend", 1f);
            return m;
        }

        /// <summary>A band standing across the door, bright at the foot and gone at the top and at both ends, and a patch on the floor.</summary>
        static Mesh MakeMesh()
        {
            const int n = 8;
            var at = new Vector3[(n + 1) * 5]; var c = new Color[at.Length]; var index = new System.Collections.Generic.List<int>();
            for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n, x = (u - .5f) * Width, side = Mathf.Sin(u * Mathf.PI);
                int b = i * 5;
                at[b] = new Vector3(x, .02f, 0); c[b] = Light * side;
                at[b + 1] = new Vector3(x, Height * .4f, 0); c[b + 1] = Light * (side * .35f);
                at[b + 2] = new Vector3(x, Height, 0); c[b + 2] = Color.clear;
                at[b + 3] = new Vector3(x, .02f, -Depth); c[b + 3] = Color.clear;
                at[b + 4] = new Vector3(x, .02f, Depth); c[b + 4] = Color.clear;
                for (int k = 0; k < 5; k++) c[b + k].a = 1f;
                if (i == n) break;
                foreach (var (p, q) in new[] { (0, 1), (1, 2), (3, 0), (0, 4) })
                    index.AddRange(new[] { b + p, b + q, b + 5 + q, b + p, b + 5 + q, b + 5 + p });
            }
            var mesh = new Mesh { name = "door sill", vertices = at, colors = c, uv = new Vector2[at.Length] };
            mesh.SetTriangles(index, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
