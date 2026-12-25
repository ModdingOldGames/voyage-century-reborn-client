using System.Collections.Generic;

namespace OpenVCO.World
{
    /// <summary>
    /// Clothes whose 0.70 model already covers the head: the turban, hood or veil of the Arabian Battle, Warrior, Sail-controller,
    /// Sailor and Vendor uniforms. 0.70 draws the worn hat into them (its player recipe has a body and a cap part and no rule
    /// between them). Here the cloth is seen and the hat is not; it stays worn and keeps its values (Soldier96 ITEM-05). The men's Sailor and Vendor uniforms
    /// (3402007, 3402009) leave the head free. Checked by tools/ClientChecks.
    /// </summary>
    public static class HeadCloth
    {
        static readonly HashSet<int> Bodies = new HashSet<int> { 3402005, 3402006, 3402008, 3402010, 3402011, 3402012, 3402013, 3402014 };

        public static bool Covers(int body) => Bodies.Contains(body);

        /// <summary>The same look without the hat when the clothes cover the head, else the look as it is.</summary>
        public static IReadOnlyDictionary<string, int> WithoutHiddenHat(IReadOnlyDictionary<string, int> look)
        {
            if (look == null || !look.TryGetValue("Hat", out int hat) || hat <= 0 || !look.TryGetValue("BodyType", out int body) || !Covers(body)) return look;
            var bare = new Dictionary<string, int>();
            foreach (var p in look) bare[p.Key] = p.Value;
            bare["Hat"] = 0;
            if (bare.ContainsKey("CapColor")) bare["CapColor"] = 0;
            return bare;
        }
    }
}
