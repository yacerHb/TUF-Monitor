using System;
using System.Collections.Generic;
using System.Text;

namespace TufMonitor.Remote
{
    /// <summary>Générateur de QR code (ISO/IEC 18004), mode octet, correction M, versions 1 à 10. Aucune dépendance.</summary>
    public sealed class QrCode
    {
        private static readonly int[] EccPerBlock = { 0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
        private static readonly int[] Blocks = { 0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };
        private readonly bool[,] _modules, _function;
        public int Version { get; private set; }
        public int Size { get; private set; }
        public bool this[int x, int y] { get { return _modules[y, x]; } }

        private QrCode(int version)
        {
            Version = version;
            Size = version * 4 + 17;
            _modules = new bool[Size, Size];
            _function = new bool[Size, Size];
        }

        public static QrCode Encode(string text)
        {
            byte[] data = Encoding.UTF8.GetBytes(text ?? string.Empty);
            for (int version = 1; version <= 10; version++)
            {
                int capacity = RawModules(version) / 8 - EccPerBlock[version] * Blocks[version];
                int countBits = version < 10 ? 8 : 16;
                if (4 + countBits + data.Length * 8 > capacity * 8) continue;
                var bits = new List<bool>();
                Append(bits, 4, 4);
                Append(bits, data.Length, countBits);
                foreach (byte b in data) Append(bits, b, 8);
                Append(bits, 0, Math.Min(4, capacity * 8 - bits.Count));
                Append(bits, 0, (8 - bits.Count % 8) % 8);
                for (int pad = 0xEC; bits.Count < capacity * 8; pad ^= 0xEC ^ 0x11) Append(bits, pad, 8);
                var words = new byte[capacity];
                for (int i = 0; i < bits.Count; i++) if (bits[i]) words[i >> 3] |= (byte)(1 << (7 - (i & 7)));

                var code = new QrCode(version);
                code.DrawFunctionPatterns();
                code.DrawCodewords(code.AddErrorCorrection(words));
                code.ChooseMask();
                return code;
            }
            throw new ArgumentException("Texte trop long pour ce QR code.");
        }

        private static void Append(List<bool> bits, int value, int length)
        {
            for (int i = length - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0);
        }

        private static int RawModules(int version)
        {
            int result = (16 * version + 128) * version + 64;
            if (version >= 2)
            {
                int align = version / 7 + 2;
                result -= (25 * align - 10) * align - 55;
                if (version >= 7) result -= 36;
            }
            return result;
        }

        private byte[] AddErrorCorrection(byte[] data)
        {
            int blocks = Blocks[Version], ecc = EccPerBlock[Version], raw = RawModules(Version) / 8;
            int shortBlocks = blocks - raw % blocks, shortLength = raw / blocks;
            var parts = new List<byte[]>();
            byte[] divisor = Divisor(ecc);
            for (int i = 0, k = 0; i < blocks; i++)
            {
                int length = shortLength - ecc + (i < shortBlocks ? 0 : 1);
                var block = new byte[shortLength + 1];
                Array.Copy(data, k, block, 0, length);
                var message = new byte[length];
                Array.Copy(data, k, message, 0, length);
                k += length;
                Remainder(message, divisor).CopyTo(block, block.Length - ecc);
                parts.Add(block);
            }
            var result = new List<byte>(raw);
            for (int i = 0; i < parts[0].Length; i++)
                for (int j = 0; j < parts.Count; j++)
                    if (i != shortLength - ecc || j >= shortBlocks) result.Add(parts[j][i]);
            return result.ToArray();
        }

        private static byte[] Divisor(int degree)
        {
            var result = new byte[degree];
            result[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    result[j] = Multiply(result[j], (byte)root);
                    if (j + 1 < degree) result[j] ^= result[j + 1];
                }
                root = Multiply((byte)root, 2);
            }
            return result;
        }

        private static byte[] Remainder(byte[] data, byte[] divisor)
        {
            var result = new byte[divisor.Length];
            foreach (byte b in data)
            {
                byte factor = (byte)(b ^ result[0]);
                Array.Copy(result, 1, result, 0, result.Length - 1);
                result[result.Length - 1] = 0;
                for (int i = 0; i < result.Length; i++) result[i] ^= Multiply(divisor[i], factor);
            }
            return result;
        }

        private static byte Multiply(byte x, byte y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return (byte)z;
        }

        private void Set(int x, int y, bool dark) { _modules[y, x] = dark; _function[y, x] = true; }

        private void DrawFunctionPatterns()
        {
            for (int i = 0; i < Size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
            Finder(3, 3); Finder(Size - 4, 3); Finder(3, Size - 4);
            int[] align = AlignmentPositions();
            for (int i = 0; i < align.Length; i++)
                for (int j = 0; j < align.Length; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == align.Length - 1) || (i == align.Length - 1 && j == 0)) continue;
                    for (int dy = -2; dy <= 2; dy++)
                        for (int dx = -2; dx <= 2; dx++) Set(align[i] + dx, align[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                }
            DrawFormat(0);
            if (Version < 7) return;
            int rem = Version;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int bits = Version << 12 | rem;
            for (int i = 0; i < 18; i++)
            {
                bool bit = ((bits >> i) & 1) != 0;
                int a = Size - 11 + i % 3, b = i / 3;
                Set(a, b, bit); Set(b, a, bit);
            }
        }

        private int[] AlignmentPositions()
        {
            if (Version == 1) return new int[0];
            int count = Version / 7 + 2, step = (Version * 4 + count * 2 + 1) / (count * 2 - 2) * 2;
            var result = new int[count];
            result[0] = 6;
            for (int i = count - 1, pos = Size - 7; i >= 1; i--, pos -= step) result[i] = pos;
            return result;
        }

        private void Finder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = cx + dx, y = cy + dy, d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    if (x >= 0 && x < Size && y >= 0 && y < Size) Set(x, y, d != 2 && d != 4);
                }
        }

        private void DrawFormat(int mask)
        {
            int data = mask, rem = data; // correction M = 00
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = (data << 10 | rem) ^ 0x5412;
            Func<int, bool> bit = i => ((bits >> i) & 1) != 0;
            for (int i = 0; i <= 5; i++) Set(8, i, bit(i));
            Set(8, 7, bit(6)); Set(8, 8, bit(7)); Set(7, 8, bit(8));
            for (int i = 9; i < 15; i++) Set(14 - i, 8, bit(i));
            for (int i = 0; i < 8; i++) Set(Size - 1 - i, 8, bit(i));
            for (int i = 8; i < 15; i++) Set(8, Size - 15 + i, bit(i));
            Set(8, Size - 8, true);
        }

        private void DrawCodewords(byte[] data)
        {
            int i = 0;
            for (int right = Size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < Size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        int y = ((right + 1) & 2) == 0 ? Size - 1 - vert : vert;
                        if (_function[y, x] || i >= data.Length * 8) continue;
                        _modules[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                        i++;
                    }
            }
        }

        private void ApplyMask(int mask)
        {
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    if (_function[y, x]) continue;
                    bool invert;
                    switch (mask)
                    {
                        case 0: invert = (x + y) % 2 == 0; break;
                        case 1: invert = y % 2 == 0; break;
                        case 2: invert = x % 3 == 0; break;
                        case 3: invert = (x + y) % 3 == 0; break;
                        case 4: invert = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: invert = x * y % 2 + x * y % 3 == 0; break;
                        case 6: invert = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: invert = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    _modules[y, x] ^= invert;
                }
        }

        private void ChooseMask()
        {
            int best = 0, minimum = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                ApplyMask(mask);
                DrawFormat(mask);
                int penalty = Penalty();
                if (penalty < minimum) { minimum = penalty; best = mask; }
                ApplyMask(mask);
            }
            ApplyMask(best);
            DrawFormat(best);
        }

        private int Penalty()
        {
            int result = 0, dark = 0;
            for (int axis = 0; axis < 2; axis++)
                for (int a = 0; a < Size; a++)
                {
                    int run = 0;
                    bool color = false;
                    for (int b = 0; b < Size; b++)
                    {
                        bool m = axis == 0 ? _modules[a, b] : _modules[b, a];
                        if (b > 0 && m == color) { run++; if (run == 5) result += 3; else if (run > 5) result++; }
                        else { color = m; run = 1; }
                        if (b + 7 <= Size && FinderLike(axis, a, b)) result += 40;
                    }
                }
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    if (_modules[y, x]) dark++;
                    if (x + 1 < Size && y + 1 < Size && _modules[y, x] == _modules[y, x + 1] && _modules[y, x] == _modules[y + 1, x] && _modules[y, x] == _modules[y + 1, x + 1]) result += 3;
                }
            int total = Size * Size;
            return result + Math.Max(0, (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1) * 10;
        }

        private bool FinderLike(int axis, int a, int b)
        {
            const string pattern = "1011101";
            for (int i = 0; i < 7; i++) if ((axis == 0 ? _modules[a, b + i] : _modules[b + i, a]) != (pattern[i] == '1')) return false;
            return Light(axis, a, b - 4) || Light(axis, a, b + 7);
        }

        private bool Light(int axis, int a, int start)
        {
            for (int i = start; i < start + 4; i++)
                if (i >= 0 && i < Size && (axis == 0 ? _modules[a, i] : _modules[i, a])) return false;
            return true;
        }
    }
}
