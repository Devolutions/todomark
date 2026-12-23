namespace Devolutions.Todomark.Sync;

using System;
using System.Collections.Generic;
using System.Text;

// A QR code for a short text, to show on a screen: bytes, medium error correction, the smallest version that holds them.
// Written here rather than taken from a package: the app draws one code, and this is all of the standard it needs.
public sealed class QrCode
{
    // Indexed by version, for medium error correction (ISO 18004, table 9).
    private static readonly int[] EccPerBlock = [-1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28];

    private static readonly int[] Blocks = [-1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49];

    private readonly bool[,] modules;

    private readonly bool[,] fixedModules;

    private readonly int version;

    private QrCode(int version, byte[] data)
    {
        this.version = version;
        this.Size = (version * 4) + 17;
        this.modules = new bool[this.Size, this.Size];
        this.fixedModules = new bool[this.Size, this.Size];
        this.DrawFixed();
        this.DrawData(this.WithErrorCorrection(data));

        // The mask that leaves the fewest long runs and blocks reads best.
        int best = 0;
        int least = int.MaxValue;
        for (int mask = 0; mask < 8; mask++)
        {
            this.Mask(mask);
            this.DrawFormat(mask);
            int penalty = this.Penalty();
            if (penalty < least)
            {
                (best, least) = (mask, penalty);
            }

            this.Mask(mask);
        }

        this.Mask(best);
        this.DrawFormat(best);
    }

    // Modules on a side, without the quiet zone (four light modules to leave around it).
    public int Size { get; }

    // True for a dark module.
    public bool this[int x, int y] => this.modules[y, x];

    public static QrCode Encode(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        for (int version = 1; version <= 40; version++)
        {
            int capacity = DataCodewords(version) * 8;
            int countBits = version < 10 ? 8 : 16;
            if (4 + countBits + (bytes.Length * 8) > capacity)
            {
                continue;
            }

            List<bool> bits = [];
            void Add(int value, int length)
            {
                for (int i = length - 1; i >= 0; i--)
                {
                    bits.Add(((value >> i) & 1) != 0);
                }
            }

            Add(4, 4);
            Add(bytes.Length, countBits);
            foreach (byte b in bytes)
            {
                Add(b, 8);
            }

            Add(0, Math.Min(4, capacity - bits.Count));
            Add(0, (8 - (bits.Count % 8)) % 8);
            for (int pad = 0xEC; bits.Count < capacity; pad ^= 0xEC ^ 0x11)
            {
                Add(pad, 8);
            }

            byte[] data = new byte[bits.Count / 8];
            for (int i = 0; i < bits.Count; i++)
            {
                if (bits[i])
                {
                    data[i >> 3] |= (byte)(1 << (7 - (i & 7)));
                }
            }

            return new QrCode(version, data);
        }

        throw new ArgumentException("Too long for a QR code.", nameof(text));
    }

    private static int RawModules(int version)
    {
        int result = (((16 * version) + 128) * version) + 64;
        if (version >= 2)
        {
            int align = (version / 7) + 2;
            result -= (((25 * align) - 10) * align) - 55;
            if (version >= 7)
            {
                result -= 36;
            }
        }

        return result;
    }

    private static int DataCodewords(int version) => (RawModules(version) / 8) - (EccPerBlock[version] * Blocks[version]);

    private void Set(int x, int y, bool dark)
    {
        this.modules[y, x] = dark;
        this.fixedModules[y, x] = true;
    }

    private void DrawFixed()
    {
        for (int i = 0; i < this.Size; i++)
        {
            this.Set(6, i, i % 2 == 0);
            this.Set(i, 6, i % 2 == 0);
        }

        this.DrawFinder(3, 3);
        this.DrawFinder(this.Size - 4, 3);
        this.DrawFinder(3, this.Size - 4);

        int[] at = this.AlignmentPositions();
        for (int i = 0; i < at.Length; i++)
        {
            for (int j = 0; j < at.Length; j++)
            {
                // Not on the three finders.
                if (!((i == 0 && j == 0) || (i == 0 && j == at.Length - 1) || (i == at.Length - 1 && j == 0)))
                {
                    for (int dy = -2; dy <= 2; dy++)
                    {
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            this.Set(at[i] + dx, at[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                        }
                    }
                }
            }
        }

        this.DrawFormat(0);
        this.DrawVersion();
    }

    private void DrawFinder(int x, int y)
    {
        for (int dy = -4; dy <= 4; dy++)
        {
            for (int dx = -4; dx <= 4; dx++)
            {
                int distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
                int xx = x + dx;
                int yy = y + dy;
                if (xx >= 0 && xx < this.Size && yy >= 0 && yy < this.Size)
                {
                    this.Set(xx, yy, distance != 2 && distance != 4);
                }
            }
        }
    }

    private int[] AlignmentPositions()
    {
        if (this.version == 1)
        {
            return [];
        }

        int count = (this.version / 7) + 2;
        int step = this.version == 32 ? 26 : (((this.version * 4) + (count * 2) + 1) / ((count * 2) - 2)) * 2;
        int[] result = new int[count];
        result[0] = 6;
        for (int i = count - 1, position = this.Size - 7; i >= 1; i--, position -= step)
        {
            result[i] = position;
        }

        return result;
    }

    // The error correction level (medium is 0) and the mask, protected by a BCH code, written twice.
    private void DrawFormat(int mask)
    {
        int data = mask;
        int rem = data;
        for (int i = 0; i < 10; i++)
        {
            rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        }

        int bits = ((data << 10) | rem) ^ 0x5412;
        bool Bit(int i) => ((bits >> i) & 1) != 0;

        for (int i = 0; i <= 5; i++)
        {
            this.Set(8, i, Bit(i));
        }

        this.Set(8, 7, Bit(6));
        this.Set(8, 8, Bit(7));
        this.Set(7, 8, Bit(8));
        for (int i = 9; i < 15; i++)
        {
            this.Set(14 - i, 8, Bit(i));
        }

        for (int i = 0; i < 8; i++)
        {
            this.Set(this.Size - 1 - i, 8, Bit(i));
        }

        for (int i = 8; i < 15; i++)
        {
            this.Set(8, this.Size - 15 + i, Bit(i));
        }

        this.Set(8, this.Size - 8, true);
    }

    private void DrawVersion()
    {
        if (this.version < 7)
        {
            return;
        }

        int rem = this.version;
        for (int i = 0; i < 12; i++)
        {
            rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
        }

        int bits = (this.version << 12) | rem;
        for (int i = 0; i < 18; i++)
        {
            bool bit = ((bits >> i) & 1) != 0;
            int a = this.Size - 11 + (i % 3);
            int b = i / 3;
            this.Set(a, b, bit);
            this.Set(b, a, bit);
        }
    }

    // Reed-Solomon codewords for each block, then the blocks interleaved as the standard reads them.
    private byte[] WithErrorCorrection(byte[] data)
    {
        int blocks = Blocks[this.version];
        int eccLength = EccPerBlock[this.version];
        int raw = RawModules(this.version) / 8;
        int shortBlocks = blocks - (raw % blocks);
        int shortLength = raw / blocks;
        byte[] divisor = Divisor(eccLength);
        byte[][] all = new byte[blocks][];
        for (int i = 0, k = 0; i < blocks; i++)
        {
            int length = shortLength - eccLength + (i < shortBlocks ? 0 : 1);
            byte[] block = new byte[shortLength + 1];
            Array.Copy(data, k, block, 0, length);
            Remainder(data.AsSpan(k, length), divisor).CopyTo(block, block.Length - eccLength);
            k += length;
            all[i] = block;
        }

        List<byte> result = [];
        for (int i = 0; i <= shortLength; i++)
        {
            for (int j = 0; j < blocks; j++)
            {
                // A short block has no codeword at the place where a long one has its last data.
                if (i != shortLength - eccLength || j >= shortBlocks)
                {
                    result.Add(all[j][i]);
                }
            }
        }

        return [.. result];
    }

    private static byte[] Divisor(int degree)
    {
        byte[] result = new byte[degree];
        result[degree - 1] = 1;
        int root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < degree; j++)
            {
                result[j] = Multiply(result[j], root);
                if (j + 1 < degree)
                {
                    result[j] ^= result[j + 1];
                }
            }

            root = Multiply(root, 2);
        }

        return result;
    }

    private static byte[] Remainder(ReadOnlySpan<byte> data, byte[] divisor)
    {
        byte[] result = new byte[divisor.Length];
        foreach (byte b in data)
        {
            int factor = b ^ result[0];
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[^1] = 0;
            for (int i = 0; i < result.Length; i++)
            {
                result[i] ^= Multiply(divisor[i], factor);
            }
        }

        return result;
    }

    // In GF(2^8) with the standard's polynomial.
    private static byte Multiply(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }

        return (byte)z;
    }

    // In pairs of columns from the right, going up then down, over every module that is not a fixed one.
    private void DrawData(byte[] data)
    {
        int i = 0;
        for (int right = this.Size - 1; right >= 1; right -= 2)
        {
            if (right == 6)
            {
                right = 5;
            }

            for (int vertical = 0; vertical < this.Size; vertical++)
            {
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j;
                    bool upward = ((right + 1) & 2) == 0;
                    int y = upward ? this.Size - 1 - vertical : vertical;
                    if (!this.fixedModules[y, x] && i < data.Length * 8)
                    {
                        this.modules[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                        i++;
                    }
                }
            }
        }
    }

    // Applied twice, a mask is undone.
    private void Mask(int mask)
    {
        for (int y = 0; y < this.Size; y++)
        {
            for (int x = 0; x < this.Size; x++)
            {
                bool invert = mask switch
                {
                    0 => (x + y) % 2 == 0,
                    1 => y % 2 == 0,
                    2 => x % 3 == 0,
                    3 => (x + y) % 3 == 0,
                    4 => ((x / 3) + (y / 2)) % 2 == 0,
                    5 => ((x * y) % 2) + ((x * y) % 3) == 0,
                    6 => (((x * y) % 2) + ((x * y) % 3)) % 2 == 0,
                    _ => (((x + y) % 2) + ((x * y) % 3)) % 2 == 0,
                };
                this.modules[y, x] ^= invert && !this.fixedModules[y, x];
            }
        }
    }

    // Runs of five or more of one colour, blocks of two by two, and how far the code is from half dark. Any mask gives a
    // code that reads; this only picks the easiest one.
    private int Penalty()
    {
        int result = 0;
        int dark = 0;
        for (int a = 0; a < this.Size; a++)
        {
            int runRow = 1;
            int runColumn = 1;
            for (int b = 0; b < this.Size; b++)
            {
                dark += this.modules[a, b] ? 1 : 0;
                if (b > 0)
                {
                    runRow = this.modules[a, b] == this.modules[a, b - 1] ? runRow + 1 : 1;
                    runColumn = this.modules[b, a] == this.modules[b - 1, a] ? runColumn + 1 : 1;
                    result += (runRow == 5 ? 3 : runRow > 5 ? 1 : 0) + (runColumn == 5 ? 3 : runColumn > 5 ? 1 : 0);
                    if (a > 0 && this.modules[a, b] == this.modules[a, b - 1] && this.modules[a, b] == this.modules[a - 1, b] && this.modules[a, b] == this.modules[a - 1, b - 1])
                    {
                        result += 3;
                    }
                }
            }
        }

        int total = this.Size * this.Size;
        return result + ((Math.Abs((dark * 20) - (total * 10)) / total) * 10);
    }
}
