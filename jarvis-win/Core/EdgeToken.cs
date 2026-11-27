using System.Buffers.Binary;
using System.Text;

namespace Jarvis.Core;

/// <summary>
/// Jeton <c>Sec-MS-GEC</c> v2 du service de lecture d'Edge (format
/// « 16 hex - 64 hex »). Microsoft a remplacé l'ancien SHA-256 simple par une
/// variante salée ; ce fichier en est le portage exact, vérifié contre le
/// vecteur de référence publié par edge-tts (horodatage 1791888000).
/// </summary>
public static class EdgeToken
{
    private const string TrustedClientToken = "6A5AA1D4EAFF4E9FB37E23D68491D6F4";

    private static readonly uint[] Sha256Initial =
    [
        0x6A09E667, 0xBB67AE85, 0x3C6EF372, 0xA54FF53A,
        0x510E527F, 0x9B05688C, 0x1F83D9AB, 0x5BE0CD19,
    ];

    private static readonly uint[] Sha256State =
    [
        0xFD9FBEA2, 0x91243CE7, 0xBE499094, 0xCD2E1E0A,
        0x6C006F49, 0x04BD35AB, 0xFEB0A7E4, 0x03EFFBD2,
    ];

    private static readonly uint[] Sha256Schedule =
    [
        0xEB24BF9E, 0x1558691F, 0xA0C09EE2, 0x0CFA32BA, 0xA622EE8C, 0xD1DD9491, 0xC0DD25A0,
        0xF9E70AB6, 0xF0C31573, 0x7058CE4E, 0x7188E606, 0x00E5AB33, 0xD258B060, 0x72766564,
    ];

    private static readonly uint[] Sha256RoundConstants =
    [
        0x428A2F98, 0x71374491, 0xB5C0FBCF, 0xE9B5DBA5, 0x3956C25B, 0x59F111F1, 0x923F82A4,
        0xAB1C5ED5, 0xD807AA98, 0x12835B01, 0x243185BE, 0x550C7DC3, 0x72BE5D74, 0x80DEB1FE,
        0x9BDC06A7, 0xC19BF174, 0xE49B69C1, 0xEFBE4786, 0x0FC19DC6, 0x240CA1CC, 0x2DE92C6F,
        0x4A7484AA, 0x5CB0A9DC, 0x76F988DA, 0x983E5152, 0xA831C66D, 0xB00327C8, 0xBF597FC7,
        0xC6E00BF3, 0xD5A79147, 0x06CA6351, 0x14292967, 0x27B70A85, 0x2E1B2138, 0x4D2C6DFC,
        0x53380D13, 0x650A7354, 0x766A0ABB, 0x81C2C92E, 0x92722C85, 0xA2BFE8A1, 0xA81A664B,
        0xC24B8B70, 0xC76C51A3, 0xD192E819, 0xD6990624, 0xF40E3585, 0x106AA070, 0x19A4C116,
        0x1E376C08, 0x2748774C, 0x34B0BCB5, 0x391C0CB3, 0x4ED8AA4A, 0x5B9CCA4F, 0x682E6FF3,
        0x748F82EE, 0x78A5636F, 0x84C87814, 0x8CC70208, 0x90BEFFFA, 0xA4506CEB, 0xBEF9A3F7,
        0xC67178F2,
    ];

    private const uint Sha256Adjustment = 0xC9DC06A7;
    private const uint Sigma0Adjustment = 0x059C0B80;
    private const uint Sigma1Adjustment = 0x000B92C0;

    private static readonly uint[] Sha256BlockConstants =
    [
        .. Sha256RoundConstants[..14], Sha256Adjustment, .. Sha256RoundConstants[15..],
    ];

    private static readonly (uint Coefficient, uint Offset)[] Cs64Coefficients =
    [
        (0xE82E91B1, 0xB32700D0), (0x44DE24C6, 0x88DFF51D), (0x3BEB65BC, 0x29514038),
        (0xC89C5933, 0xB328CBDF), (0x8D1EC211, 0xD405B4D5), (0x314EF5D5, 0x26E55F3C),
        (0xE92491B1, 0x607801C6), (0xF0A5B9D5, 0x82B2C1FB), (0x06064CF3, 0xFA51A3DA),
        (0xDA79FA60, 0x207CC464), (0xBED20560, 0x3C3C74F3), (0x89F9C9F8, 0xD2D14B61),
        (0x35FA38C6, 0xBB04A2C1), (0xCB49E3C6, 0xC5626167),
    ];

    private const uint Cs64Factor = 0x82893933;
    private const uint Cs64Adjustment0 = 0xF2F90B1A;
    private const uint Cs64Adjustment1 = 0x0B1A0000;
    private const uint Mask = 0xFFFFFFFF;

    /// <summary>Le jeton à envoyer, ou un jeton fixe pour vérifier le portage.</summary>
    public static string Generate(double? unixTimestamp = null)
    {
        double seconds = unixTimestamp ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        seconds += 11644473600;
        seconds -= seconds % 300;
        double ticks = seconds * 10_000_000;
        byte[] data = Encoding.ASCII.GetBytes(((long)ticks).ToString() + TrustedClientToken);
        return TokenHash(data);
    }

    private static string TokenHash(byte[] data)
    {
        byte[] digest = Sha256Digest(data);
        (uint first, uint second) = Cs64Digest(data, digest);
        return Convert.ToHexString(
            [
                .. BitConverter.GetBytes(first), .. BitConverter.GetBytes(second),
            ]) + "-" + Convert.ToHexString(digest);
    }

    private static uint Rol16(uint value) => (value << 16) | (value >> 16);

    private static uint Sigma0(uint value) =>
        (value >> 7) ^ (value << 25) ^ (value >> 18) ^ (value << 14) ^ (value >> 3);

    private static uint Sigma1(uint value) =>
        (value >> 17) ^ (value << 15) ^ (value >> 19) ^ (value << 13) ^ (value >> 10);

    private static uint[] Rounds(uint[] state, uint[] words, int firstRound = 0)
    {
        ulong a = state[0], b = state[1], c = state[2], d = state[3];
        ulong e = state[4], f = state[5], g = state[6], h = state[7];
        uint[] constants = firstRound == 14 ? Sha256BlockConstants : Sha256RoundConstants;
        ulong mask = Mask;
        int aligned = Math.Min(64, (firstRound + 7) / 8 * 8);

        for (int index = firstRound; index < aligned; index++)
        {
            ulong rotE = e * 0x100000001UL;
            ulong rotA = a * 0x100000001UL;
            ulong t1 = h + ((rotE >> 6) ^ (rotE >> 11) ^ (rotE >> 25)) +
                (g ^ (e & (f ^ g))) + constants[index] + words[index];
            ulong t2 = ((rotA >> 2) ^ (rotA >> 13) ^ (rotA >> 22)) + ((a & b) | (c & (a | b)));
            // Python décale les huit registres à chaque tour : a→b→c→d et d→e→…→h.
            ulong newA = (t1 + t2) & mask;
            ulong newE = (d + t1) & mask;
            h = g;
            g = f;
            f = e;
            e = newE;
            d = c;
            c = b;
            b = a;
            a = newA;
        }

        for (int index = aligned; index < 64; index += 8)
        {
            ulong rotE = e * 0x100000001UL;
            ulong rotA = a * 0x100000001UL;
            ulong t1 = h + ((rotE >> 6) ^ (rotE >> 11) ^ (rotE >> 25)) +
                (g ^ (e & (f ^ g))) + constants[index] + words[index];
            d = (d + t1) & mask;
            h = (t1 + ((rotA >> 2) ^ (rotA >> 13) ^ (rotA >> 22)) + ((a & b) | (c & (a | b)))) & mask;

            rotE = d * 0x100000001UL;
            rotA = h * 0x100000001UL;
            t1 = g + ((rotE >> 6) ^ (rotE >> 11) ^ (rotE >> 25)) +
                (f ^ (d & (e ^ f))) + constants[index + 1] + words[index + 1];
            c = (c + t1) & mask;
            g = (t1 + ((rotA >> 2) ^ (rotA >> 13) ^ (rotA >> 22)) + ((h & a) | (b & (h | a)))) & mask;

            rotE = c * 0x100000001UL;
            rotA = g * 0x100000001UL;
            t1 = f + ((rotE >> 6) ^ (rotE >> 11) ^ (rotE >> 25)) +
                (e ^ (c & (d ^ e))) + constants[index + 2] + words[index + 2];
            b = (b + t1) & mask;
            f = (t1 + ((rotA >> 2) ^ (rotA >> 13) ^ (rotA >> 22)) + ((g & h) | (a & (g | h)))) & mask;

            rotE = b * 0x100000001UL;
            rotA = f * 0x100000001UL;
            t1 = e + ((rotE >> 6) ^ (rotE >> 11) ^ (rotE >> 25)) +
                (d ^ (b & (c ^ d))) + constants[index + 3] + words[index + 3];
            a = (a + t1) & mask;
            e = (t1 + ((rotA >> 2) ^ (rotA >> 13) ^ (rotA >> 22)) + ((f & g) | (h & (f | g)))) & mask;

            rotE = a * 0x100000001UL;
            rotA = e * 0x100000001UL;
            t1 = d + ((rotE >> 6) ^ (rotE >> 11) ^ (rotE >> 25)) +
                (c ^ (a & (b ^ c))) + constants[index + 4] + words[index + 4];
            h = (h + t1) & mask;
            d = (t1 + ((rotA >> 2) ^ (rotA >> 13) ^ (rotA >> 22)) + ((e & f) | (g & (e | f)))) & mask;

            rotE = h * 0x100000001UL;
            rotA = d * 0x100000001UL;
            t1 = c + ((rotE >> 6) ^ (rotE >> 11) ^ (rotE >> 25)) +
                (b ^ (h & (a ^ b))) + constants[index + 5] + words[index + 5];
            g = (g + t1) & mask;
            c = (t1 + ((rotA >> 2) ^ (rotA >> 13) ^ (rotA >> 22)) + ((d & e) | (f & (d | e)))) & mask;

            rotE = g * 0x100000001UL;
            rotA = c * 0x100000001UL;
            t1 = b + ((rotE >> 6) ^ (rotE >> 11) ^ (rotE >> 25)) +
                (a ^ (g & (h ^ a))) + constants[index + 6] + words[index + 6];
            f = (f + t1) & mask;
            b = (t1 + ((rotA >> 2) ^ (rotA >> 13) ^ (rotA >> 22)) + ((c & d) | (e & (c | d)))) & mask;

            rotE = f * 0x100000001UL;
            rotA = b * 0x100000001UL;
            t1 = a + ((rotE >> 6) ^ (rotE >> 11) ^ (rotE >> 25)) +
                (h ^ (f & (g ^ h))) + constants[index + 7] + words[index + 7];
            e = (e + t1) & mask;
            a = (t1 + ((rotA >> 2) ^ (rotA >> 13) ^ (rotA >> 22)) + ((b & c) | (d & (b | c)))) & mask;
        }

        return [(uint)a, (uint)b, (uint)c, (uint)d, (uint)e, (uint)f, (uint)g, (uint)h];
    }

    private static void Expand(uint[] words, int firstWord = 16)
    {
        for (int index = firstWord; index < 64; index++)
        {
            uint x = words[index - 2], y = words[index - 15];
            ulong sigma1 = (ulong)((x >> 17) ^ (x << 15) ^ (x >> 19) ^ (x << 13) ^ (x >> 10));
            ulong sigma0 = (ulong)((y >> 7) ^ (y << 25) ^ (y >> 18) ^ (y << 14) ^ (y >> 3));
            words[index] = (uint)((sigma1 + words[index - 7] + sigma0 + words[index - 16]) & Mask);
        }
    }

    private static uint[] Init(byte[] head)
    {
        uint[] words = new uint[64];
        words[14] = (uint)((head[0] << 16) | (head[1] << 8) | head[2]);
        words[15] = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(3, 4));

        for (int index = 16; index < 30; index++)
        {
            ulong value = Sha256Schedule[index - 16];
            if (index - 2 >= 14)
            {
                value += index == 16
                    ? Sigma1(words[index - 2]) ^ Sigma1Adjustment
                    : Sigma1(words[index - 2]);
            }
            if (index - 7 >= 14)
            {
                value += words[index - 7];
            }
            if (index - 15 >= 14)
            {
                value += index == 29
                    ? Sigma0(words[index - 15]) ^ Sigma0Adjustment
                    : Sigma0(words[index - 15]);
            }
            words[index] = (uint)(value & Mask);
        }

        words[30] = (Sigma1(words[28]) + words[23] + Sigma0(words[15]) + words[14] +
            Sha256Adjustment - Sha256RoundConstants[14]) & Mask;
        Expand(words, 31);

        uint[] working = Rounds(Sha256State, words, 14);
        uint[] state = new uint[8];
        for (int index = 0; index < 8; index++)
        {
            state[index] = (Sha256Initial[index] + working[index]) & Mask;
        }
        return state;
    }

    private static byte[] Sha256Digest(byte[] data)
    {
        int length = 57 + data.Length;
        var padded = new List<byte>(data.Length + 72);
        for (int index = 7; index < data.Length; index++)
        {
            padded.Add(data[index]);
        }
        padded.Add(0x80);
        int zeros = (55 - length) % 64;
        if (zeros < 0)
        {
            zeros += 64;
        }
        padded.AddRange(new byte[zeros]);
        Span<byte> sizeBytes = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(sizeBytes, (ulong)(length * 8));
        padded.AddRange(sizeBytes.ToArray());

        uint[] state = Init(data[..7]);
        for (int offset = 0; offset < padded.Count; offset += 64)
        {
            var words = new uint[64];
            for (int index = 0; index < 16; index++)
            {
                words[index] = BinaryPrimitives.ReadUInt32BigEndian(
                    padded.GetRange(offset + index * 4, 4).ToArray());
            }
            Expand(words);
            uint[] working = Rounds(state, words);
            for (int index = 0; index < 8; index++)
            {
                state[index] = (state[index] + working[index]) & Mask;
            }
        }

        var digest = new byte[32];
        for (int index = 0; index < 8; index++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(digest.AsSpan(index * 4, 4), state[index]);
        }
        return digest;
    }

    private static (uint, uint) Cs64Digest(byte[] data, byte[] digest)
    {
        uint keyA = BinaryPrimitives.ReadUInt32LittleEndian(digest) | 1;
        uint keyB = BinaryPrimitives.ReadUInt32LittleEndian(digest.AsSpan(4)) | 1;
        uint[] factors = [keyA * Cs64Factor & Mask, keyB * Cs64Factor & Mask];

        var terms = new List<uint>();
        var offsets = new List<uint>();
        for (int index = 0; index < Cs64Coefficients.Length; index++)
        {
            terms.Add(Cs64Coefficients[index].Coefficient * factors[index % 2] & Mask);
        }
        foreach ((uint _, uint offset) in Cs64Coefficients)
        {
            offsets.Add(offset);
        }

        byte[] withZero = [0, .. data];
        int paddedLength = withZero.Length + (4 - withZero.Length % 4) % 4;
        var buffer = new byte[paddedLength];
        withZero.CopyTo(buffer, 0);
        var words = new List<uint>();
        for (int index = 0; index < paddedLength; index += 4)
        {
            words.Add(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(index, 4)));
        }
        if (words.Count % 2 == 1)
        {
            words.Add(0);
        }

        for (int index = 0; index < words.Count; index++)
        {
            uint word = words[index];
            uint term = word * (index % 2 == 0 ? keyA : keyB);
            uint offset = Rol16(word) * (index % 2 == 0 ? 0xEF0569FB : 0xC31713DB);
            if (index == 0)
            {
                term += Cs64Adjustment0 * factors[0];
                offset += Cs64Adjustment1;
            }
            terms.Add(term & Mask);
            offsets.Add(offset & Mask);
        }

        uint swapAcc = 0, swapLast = 0, state = 0, acc = 0;
        for (int index = 0; index < terms.Count; index += 2)
        {
            uint x = terms[index], y = terms[index + 1];
            uint t = Rol16(offsets[index] + x & Mask);
            uint q = t * 0x76F50F34 & Mask;
            swapAcc += Rol16(q) * 0xC3EFEA97 + q & Mask;

            t = Rol16(offsets[index + 1] + y & Mask);
            q = t * 0x1881CE3C & Mask;
            swapLast = Rol16(q) * 0x35BD1EC9 + q & Mask;
            swapAcc = swapAcc + swapLast & Mask;

            state = (state * keyA + x) & Mask;
            state = Rol16(state) * 0xCF98B111 & Mask;
            state = Rol16(state) * 0x87085B9F & Mask;
            state = Rol16(state) * 0x12CEB96D & Mask;
            state = Rol16(state) * 0x257E1D83 & Mask;
            acc += state;

            t = (state * keyB + y) & Mask;
            t = Rol16(t) * 0xA27416F5 & Mask;
            t = Rol16(t) * 0xD38396FF & Mask;
            state = Rol16(Rol16(t) * 0x7C932B89 & Mask) * 0xBFA49F69 & Mask;
            acc = acc + state & Mask;
        }

        return (swapLast ^ state, swapAcc ^ acc);
    }
}
