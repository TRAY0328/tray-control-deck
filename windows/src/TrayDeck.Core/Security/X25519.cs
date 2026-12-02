using System.Security.Cryptography;

namespace TrayDeck.Core.Security;

/// <summary>
/// X25519 (RFC 7748) in managed code — the key agreement for the v2.2.0 end-to-end layer.
///
/// The field is sixteen 16-bit limbs held in <see cref="long"/> (the TweetNaCl representation): products of two limbs
/// stay far inside 64 bits, the carry step needs no wide integers, and the ladder runs the same number of operations
/// for every bit. It is deliberately the compact, widely reviewed formulation rather than a hand-optimised one: this
/// code runs once per session, and being obviously correct matters more than being fast.
/// Verified against the RFC 7748 §5.2 and §6.1 vectors, including the 1,000-iteration chain, in DeckV22E2eeTests.
/// </summary>
public static class X25519
{
    public const int KeySize = 32;

    public static byte[] BasePoint { get; } = CreateBasePoint();

    private static byte[] CreateBasePoint()
    {
        var b = new byte[32];
        b[0] = 9;
        return b;
    }

    public static (byte[] privateKey, byte[] publicKey) GenerateKeyPair()
    {
        var priv = RandomNumberGenerator.GetBytes(32);
        return (priv, PublicKey(priv));
    }

    public static byte[] Clamp(ReadOnlySpan<byte> scalar)
    {
        if (scalar.Length != 32) throw new ArgumentException("scalar must be 32 bytes", nameof(scalar));
        var k = scalar.ToArray();
        k[0] &= 248;
        k[31] &= 127;
        k[31] |= 64;
        return k;
    }

    public static byte[] PublicKey(ReadOnlySpan<byte> privateKey) => ScalarMult(privateKey, BasePoint);

    public static byte[] ScalarMult(ReadOnlySpan<byte> scalar, ReadOnlySpan<byte> uCoordinate)
    {
        if (scalar.Length != 32 || uCoordinate.Length != 32) throw new ArgumentException("X25519 inputs are 32 bytes");
        var z = scalar.ToArray();
        z[31] = (byte)((z[31] & 127) | 64);
        z[0] &= 248;

        var x = Unpack(uCoordinate);

        var a = new long[16]; var b = new long[16]; var c = new long[16]; var d = new long[16];
        var e = new long[16]; var f = new long[16];
        for (int i = 0; i < 16; i++) b[i] = x[i];
        a[0] = 1; d[0] = 1;

        for (int i = 254; i >= 0; i--)
        {
            int r = (z[i >> 3] >> (i & 7)) & 1;
            Select25519(a, b, r);
            Select25519(c, d, r);
            Add(e, a, c);
            Sub(a, a, c);
            Add(c, b, d);
            Sub(b, b, d);
            Square(d, e);
            Square(f, a);
            Mul(a, c, a);
            Mul(c, b, e);
            Add(e, a, c);
            Sub(a, a, c);
            Square(b, a);
            Sub(c, d, f);
            Mul(a, c, C121665);
            Add(a, a, d);
            Mul(c, c, a);
            Mul(a, d, f);
            Mul(d, b, x);
            Square(b, e);
            Select25519(a, b, r);
            Select25519(c, d, r);
        }

        // a * c^(p-2)
        Inverse(c, c);
        Mul(a, a, c);
        return Pack(a);
    }

    private static readonly long[] C121665 = Build121665();

    private static long[] Build121665()
    {
        var v = new long[16];
        v[0] = 0xDB41; // 121665 = 0x1DB41
        v[1] = 1;
        return v;
    }

    private static long[] Unpack(ReadOnlySpan<byte> n)
    {
        if (n.Length != 32) throw new ArgumentException("X25519 coordinate is 32 bytes");
        var o = new long[16];
        for (int i = 0; i < 16; i++) o[i] = n[2 * i] + ((long)n[2 * i + 1] << 8);
        o[15] &= 0x7fff;
        return o;
    }

    private static byte[] Pack(long[] n)
    {
        var t = n.ToArray();
        Carry(t); Carry(t); Carry(t);
        var m = new long[16];
        for (int j = 0; j < 2; j++)
        {
            m[0] = t[0] - 0xffed;
            for (int i = 1; i < 15; i++)
            {
                m[i] = t[i] - 0xffff - ((m[i - 1] >> 16) & 1);
                m[i - 1] &= 0xffff;
            }
            m[15] = t[15] - 0x7fff - ((m[14] >> 16) & 1);
            long b = (m[15] >> 16) & 1;
            m[14] &= 0xffff;
            Select25519(t, m, (int)(1 - b));
        }
        var o = new byte[32];
        for (int i = 0; i < 16; i++)
        {
            o[2 * i] = (byte)(t[i] & 0xff);
            o[2 * i + 1] = (byte)(t[i] >> 8);
        }
        return o;
    }

    private static void Carry(long[] o)
    {
        for (int i = 0; i < 16; i++)
        {
            o[i] += 1L << 16;
            long c = o[i] >> 16;
            if (i < 15) o[i + 1] += c - 1;
            else o[0] += 38 * (c - 1);
            o[i] -= c << 16;
        }
    }

    private static void Select25519(long[] p, long[] q, int b)
    {
        long c = ~(b - 1);
        for (int i = 0; i < 16; i++)
        {
            long t = c & (p[i] ^ q[i]);
            p[i] ^= t;
            q[i] ^= t;
        }
    }

    private static void Add(long[] o, long[] a, long[] b)
    {
        for (int i = 0; i < 16; i++) o[i] = a[i] + b[i];
    }

    private static void Sub(long[] o, long[] a, long[] b)
    {
        for (int i = 0; i < 16; i++) o[i] = a[i] - b[i];
    }

    private static void Mul(long[] o, long[] a, long[] b)
    {
        var t = new long[31];
        for (int i = 0; i < 16; i++)
            for (int j = 0; j < 16; j++)
                t[i + j] += a[i] * b[j];
        for (int i = 0; i < 15; i++) t[i] += 38 * t[i + 16];
        for (int i = 0; i < 16; i++) o[i] = t[i];
        Carry(o);
        Carry(o);
    }

    private static void Square(long[] o, long[] a) => Mul(o, a, a);

    private static void Inverse(long[] o, long[] i)
    {
        var c = i.ToArray();
        for (int a = 253; a >= 0; a--)
        {
            Square(c, c);
            if (a != 2 && a != 4) Mul(c, c, i);
        }
        Array.Copy(c, o, 16);
    }
}
