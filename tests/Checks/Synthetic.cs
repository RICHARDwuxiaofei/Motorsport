using System.Buffers.Binary;
using System.Text;
using Nagi.Core;

namespace Nagi.Checks;

static class Synthetic
{
    public static void I(byte[] b, int at, int n) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), n);
    public static void F(byte[] b, int at, float n) => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(at), n);
    public static void S(byte[] b, int at, string name) => Encoding.UTF8.GetBytes(name).CopyTo(b, at);
    public static Snapshot Evo()
    {
        byte[] p = new byte[800], g = new byte[4900], s = new byte[208];
        I(p, 0, 41); F(p, 4, .75f); F(p, 8, .125f); F(p, 12, 35);
        I(p, 16, 5); I(p, 20, 7450); F(p, 24, (float)Math.PI / 2); F(p, 28, 188.25f);
        F(p, 88, 26.8f); F(p, 152, 91); F(p, 364, .5f); I(p, 588, 8500);
        I(g, 0, 17); I(g, 4, 2);
        g[8] = g[24] = 7;
        F(g, 84, .125f); I(g, 184, -90); I(g, 188, 45234); F(g, 1244, .35f);
        g[1872] = 3; g[1874] = 5;
        I(g, 2384, 2); I(g, 2396, 118025); I(g, 2400, 117223);
        S(g, 2819, "1:56.045"); S(g, 3086, "ks_bmw_m4_gt3"); g[3121] = 1;
        g[3940] = 8; g[3940 + 16] = 7;
        F(g, 3124, 888); F(g, 3136, 12); F(g, 3140, 24); F(g, 3144, -14);
        S(s, 0, "test"); S(s, 15, "0.10.2"); S(s, 36, "Practice");
        S(s, 136, "Nürburgring"); S(s, 169, "gp"); F(s, 204, 5148);
        return new(1000, 1234, Wire.Evo, p, g, s);
    }
}
