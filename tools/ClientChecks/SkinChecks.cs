using System;
using System.Linq;
using OpenVCO.Formats.Models;
using OpenVCO.ItemModels;

namespace OpenVCO.ClientChecks
{
    /// <summary>A body with bare skin besides its hands: which materials the check tool lets through, and what a dye colours.</summary>
    static class SkinChecks
    {
        public static void Run(Action<bool, string> check)
        {
            (string, string, int) coat = ("garment", "t0", 2048), hand = ("hand_skin", "t1", 64), chest = ("chest_skin", "t2", 512);
            string Fault(string hands, params (string, string, int)[] m) => ItemModel.BodyMaterialFault(hands, m, "t0");
            check(Fault("", coat, hand) == null, "garment and hands need no hands.material");
            check(Fault("hand_skin", coat, hand, chest) == null, "bare chest as a third material is allowed");
            check(Fault("", coat, hand, chest) != null, "a third material without hands.material is refused");
            check(Fault("glove", coat, hand, chest) != null, "hands.material has to name one of the three");
            check(Fault("chest_skin", coat, hand, chest) != null, "a second pair of hands is no bare skin");
            check(Fault("hand_skin", coat, hand, ("belt", "t2", 512)) != null, "a third material that is no skin is refused");
            check(Fault("hand_skin", coat, hand, ("chest_skin", "t2", 1024)) != null, "the chest's texture is 512 px at most");
            check(Fault("hand_skin", coat, hand, ("chest_skin", "t0", 512)) != null, "the chest needs a texture of its own");
            check(Fault("hand_skin", coat, hand, chest, ("neck_skin", "t3", 64)) != null, "a fourth material is refused");

            // the chest has the most triangles here, and the dye still goes to the garment
            var names = new[] { "garment", "hand_skin", "chest_skin" };
            var gm = new GmModel
            {
                Textures = new[] { "t0", "t1", "t2" },
                Materials = names.Select((n, i) => new GmMaterial { Name = n, LayerKinds = new[] { 1, 0, 0, 0 }, LayerTextures = new[] { i, -1, -1, -1 } }).ToArray(),
                Objects = new[] { 100, 50, 900 }.Select((t, i) => new GmObject { MaterialIndex = i, TriangleCount = t }).ToArray(),
            };
            var model = new ItemModel { DyedTexture = ItemModel.MainTexture(gm) };
            foreach (string t in new[] { "t0@1", "t2@1" }) model.Images[t] = null;
            check(model.DyedTexture == "t0" && model.Dyed("t0", 1) == "t0@1" && model.Dyed("t2", 1) == "t2" && model.Dyed("t1", 1) == "t1", "a dye colours the garment, not the chest or the hands");
        }
    }
}
