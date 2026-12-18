using UnityEngine;

namespace OpenVCO.World.Town
{
    internal static partial class TownProps
    {
        static void Tableware(Builder b, string name)
        {
            var o = Vector3.zero;
            switch (name)
            {
                case "Wine":
                case "Bottle":
                    b.Turn(Glass, o, 24, 1, (-.103f, 0), (-.107f, .032f), (-.105f, .039f), (-.094f, .042f), (.041f, .042f),
                        (.055f, .04f), (.067f, .034f), (.081f, .022f), (.095f, .016f), (.152f, .015f), (.155f, .019f),
                        (.167f, .019f), (.17f, .015f), (.17f, .012f), (.152f, .012f), (.149f, 0));
                    b.Turn(Paper, o, 24, 1, (-.072f, .0424f), (-.016f, .0424f));
                    b.Turn(Wax, o, 24, 1, (.126f, .0158f), (.151f, .0156f));
                    break;
                case "Bread":
                    // The crumb shows through three cuts in the crust.
                    b.Turn(Crust, o, 32, 1.42f, (-.036f, 0), (-.035f, .043f), (-.028f, .055f),
                        (-.012f, .06f), (.004f, .059f), (.018f, .053f), (.031f, .043f), (.04f, .026f), (.043f, 0));
                    for (int i = -1; i <= 1; i++)
                    {
                        float y = .0435f - .005f * i * i;
                        for (int j = -6; j < 6; j++)
                        {
                            Vector3 Score(int k, float lip) => new Vector3(k * .005f, y - .00018f * k * k - Mathf.Abs(lip) * .16f,
                                i * .032f + k * .0018f + lip);
                            b.Face(Crumb, Score(j, -.004f), Score(j, .004f), Score(j + 1, .004f), Score(j + 1, -.004f));
                        }
                    }
                    break;
                case "Cheese":
                    Wedge(b);
                    break;
                case "Meat":
                    b.Turn(Bone, o, 16, 1, (-.083f, 0), (-.082f, .018f), (-.073f, .022f), (-.058f, .015f),
                        (-.024f, .012f), (.04f, .018f), (.044f, 0));
                    b.Turn(Roast, o, 26, 1.1f, (-.008f, .013f), (.009f, .023f), (.021f, .029f), (.042f, .047f),
                        (.064f, .052f), (.083f, .054f), (.102f, .047f), (.115f, .034f), (.12f, .019f), (.121f, 0));
                    break;
                case "Fruit bite": Orchard(b, o, false, 24); break;
                case "Spoon":
                    b.Turn(Steel, o, 12, .49f, (-.061f, 0), (-.056f, .013f), (-.03f, .012f), (.018f, .008f), (.11f, .005f), (.125f, .011f));
                    for (int i = 0; i < 20; i++)
                    {
                        Vector3 Rim(int j, float r)
                        {
                            float a = j * Mathf.PI * .1f;
                            return new Vector3(.031f * r * Mathf.Sin(a), .154f + .043f * r * Mathf.Cos(a), .013f * (r * r - 1));
                        }
                        int n = b.Vertex(Steel, Rim(i, 0), .5f, .5f);
                        b.Vertex(Steel, Rim(i + 1, .64f), .2f, .2f);
                        b.Vertex(Steel, Rim(i, .64f), .8f, .8f);
                        b.Tri(n, n + 1, n + 2);
                        b.Face(Pewter, Rim(i, .64f), Rim(i + 1, .64f), Rim(i + 1, 1), Rim(i, 1));
                    }
                    break;
                case "Stew":
                case "Fruit":
                case "Supper":
                    Dish(b, name);
                    break;
                default: throw new System.ArgumentException(name);
            }
        }

        static void Wedge(Builder b)
        {
            // A sector cut from a round cheese. The curved back retains its rind.
            Vector3 At(int n, float y, float inset = 0)
            {
                float a = (n - 8) * .057f;
                return new Vector3((.145f - inset) * Mathf.Sin(a), y, .08f - (.145f - inset) * Mathf.Cos(a));
            }
            Vector3 tip = new Vector3(0, 0, .08f);
            for (int i = 0; i < 16; i++)
            {
                b.Face(Rind, At(i, -.032f), At(i, .032f), At(i + 1, .032f), At(i + 1, -.032f));
                foreach (int side in new[] { -1, 1 })
                {
                    float y = side * .036f;
                    var p = At(i, y, .004f); var q = At(i + 1, y, .004f);
                    b.Face(Rind, At(i, side * .032f), p, q, At(i + 1, side * .032f));
                    int k = b.Vertex(Cheese, tip + Vector3.up * y, .5f, 1);
                    b.Vertex(Cheese, p, .5f + p.x * 7, .5f + p.z * 6);
                    b.Vertex(Cheese, q, .5f + q.x * 7, .5f + q.z * 6);
                    b.Tri(k, k + (side > 0 ? 2 : 1), k + (side > 0 ? 1 : 2));
                }
            }
            var h = Vector3.up * .036f;
            foreach (int i in new[] { 0, 16 }) b.Face(Cheese, tip - h, At(i, -.036f), At(i, .036f), tip + h);
        }

        static void Orchard(Builder b, Vector3 p, bool pear, int sides = 14)
        {
            if (pear) b.Turn(Pear, p, sides, 1, (-.04f, 0), (-.04f, .021f), (-.032f, .037f), (-.013f, .043f),
                (.008f, .039f), (.03f, .026f), (.061f, .017f), (.068f, .011f), (.066f, 0));
            else b.Turn(Apple, p, sides, 1, (-.033f, 0), (-.038f, .017f), (-.03f, .032f), (-.015f, .04f),
                (.007f, .046f), (.021f, .045f), (.034f, .036f), (.04f, .024f), (.038f, .015f), (.025f, 0));
            p.y += pear ? .061f : .024f;
            b.Round(Handle, p.y, p.y + .032f, .003f, .002f, 7, p.x, p.z);
            p.y += .023f;
            b.Face(Leaf, p, p + new Vector3(.013f, .01f, .009f), p + new Vector3(.038f, .004f, .003f), p + new Vector3(.019f, .007f, -.012f));
        }

        static void Dish(Builder b, string name)
        {
            bool soup = name == "Stew";
            float y = soup ? .077f : .038f;
            var o = Vector3.zero;
            b.Turn(Clay, o, 32, 1, (0, 0), (0, .074f), (.007f, .08f), (.009f, .108f), (y * .59f, .149f), (y, .175f));
            b.Turn(China, o, 32, 1, (y - .005f, .174f), (y, .177f), (y + .006f, .174f), (y + .006f, .164f), (y + .001f, .161f),
                (.022f, .114f), (.02f, .1f));
            b.Turn(Glass, o, 32, 1, (y + .005f, .166f), (y + .007f, .167f), (y + .007f, .17f), (y + .005f, .171f));
            b.Disc(China, Vector3.up * .02f, .102f, 1, 32);
            if (soup)
            {
                b.Disc(Broth, Vector3.up * .067f, .154f, 1, 32);
                for (int i = 0; i < 14; i++)
                {
                    float radius = .034f + .007f * i;
                    var p = new Vector3(Mathf.Sin(i * 2.4f) * radius, .067f, Mathf.Cos(i * 2.4f) * radius);
                    float r = .011f + .003f * (i % 4);
                    b.Turn(i % 3 == 0 ? Leaf : i % 3 == 1 ? Roast : Rind, p, 9, 1.26f, (-.004f, r), (.005f, r * .91f), (.011f, r * .6f), (.012f, 0));
                }
            }
            else if (name == "Fruit")
            {
                Orchard(b, new Vector3(-.064f, .061f, -.046f), false);
                Orchard(b, new Vector3(.014f, .064f, .069f), true);
                Orchard(b, new Vector3(.063f, .063f, -.019f), false);
                Orchard(b, new Vector3(-.008f, .116f, -.014f), false);
                for (int i = 0; i < 14; i++)
                {
                    var p = new Vector3(-.021f + .045f * Mathf.Cos(2.4f * i), .039f + i * .0033f, -.099f + .024f * Mathf.Sin(2.4f * i));
                    b.Turn(Grape, p, 9, 1, (-.016f, 0), (-.01f, .013f), (.003f, .016f), (.013f, .01f), (.016f, 0));
                }
            }
            else
            {
                for (int i = 0; i < 4; i++)
                {
                    var p = new Vector3(-.054f + i * .009f, .025f + i * .009f, .062f - i * .04f);
                    b.Turn(Roast, p, 20, .8f, (-.004f, 0), (0, .064f), (.022f, .066f), (.03f, .059f));
                    b.Disc(Slice, p + Vector3.up * .03f, .061f, .8f, 20);
                }
                for (int i = -1; i <= 1; i++)
                {
                    var p = new Vector3(.084f - i * i * .012f, .026f, .069f * i);
                    b.Turn(Leaf, p, 12, .97f, (0, 0), (.01f, .046f), (.016f, .043f), (.011f, 0));
                    b.Turn(Crust, p, 14, .91f, (.009f, .026f), (.024f, .037f), (.043f, .033f), (.052f, .015f), (.053f, 0));
                }
            }
        }
    }
}
