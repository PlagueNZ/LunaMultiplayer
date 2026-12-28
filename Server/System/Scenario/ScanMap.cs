using System;
using System.IO;

namespace Server.System.Scenario
{
    /// <summary>
    /// PiMP (28 Dec 2026): SCANsat's coverage map of one body, as text in its scenario (SCANdata.shortSerialize): 360 x 180
    /// cells of 16 flags, one flag per kind of scan, wrapped by .NET's BinaryFormatter, compressed with LZF, then base64
    /// with '-' for '/' and '_' for '='. BinaryFormatter is gone from .NET 10 and not needed: for a byte array its output
    /// is a fixed 27 byte header, the bytes, and one end byte, so the header is checked and passed on as it came.
    /// </summary>
    public static class ScanMap
    {
        private const int HeaderLength = 27;
        private const int LengthOffset = 22;
        private const int CellBytes = 360 * 180 * 2;
        private const int RawLength = HeaderLength + CellBytes + 1;

        /// <summary>
        /// Adds what the server has to what a game sent. <paramref name="joined"/> is the incoming text itself when it
        /// already holds everything. False when either text is not a map this code knows; then nothing may be concluded.
        /// </summary>
        public static bool TryJoin(string existing, string incoming, out string joined, out bool added)
        {
            joined = incoming;
            added = false;
            if (existing == incoming) return true;
            if (!TryDecode(existing, out var have) || !TryDecode(incoming, out var sent)) return false;

            var sentHasMore = false;
            for (var i = HeaderLength; i < HeaderLength + CellBytes; i++)
            {
                var both = (byte)(have[i] | sent[i]);
                if (both != sent[i]) added = true;
                if (both != have[i]) sentHasMore = true;
                sent[i] = both;
            }
            if (added) joined = sentHasMore ? Encode(sent) : existing;
            return true;
        }

        public static bool TryDecode(string text, out byte[] raw)
        {
            raw = null;
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                var data = Decompress(Convert.FromBase64String(text.Replace('-', '/').Replace('_', '=')));
                // Record 0 (stream header), record 15 (array of a primitive), the length, type 2 (byte), and the end record 11.
                if (data == null || data[0] != 0 || data[17] != 15 || BitConverter.ToInt32(data, LengthOffset) != CellBytes
                    || data[HeaderLength - 1] != 2 || data[RawLength - 1] != 11) return false;
                raw = data;
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        public static string Encode(byte[] raw) => Convert.ToBase64String(Compress(raw)).Replace('/', '-').Replace('=', '_');

        /// <summary>LZF. Null unless it gives exactly one map: the text comes from a game, so its size is not trusted.</summary>
        private static byte[] Decompress(byte[] input)
        {
            var output = new byte[RawLength];
            int i = 0, o = 0;
            while (i < input.Length)
            {
                int control = input[i++];
                if (control < 32)
                {
                    var count = control + 1;
                    if (i + count > input.Length || o + count > output.Length) return null;
                    Buffer.BlockCopy(input, i, output, o, count);
                    i += count;
                    o += count;
                    continue;
                }

                var length = (control >> 5) + 2;
                if (length == 9)
                {
                    if (i >= input.Length) return null;
                    length += input[i++];
                }
                if (i >= input.Length) return null;
                var from = o - ((control & 31) << 8) - input[i++] - 1;
                if (from < 0 || o + length > output.Length) return null;
                // Byte by byte: the source may run into what is being written.
                while (length-- > 0) output[o++] = output[from++];
            }
            return o == output.Length ? output : null;
        }

        private static byte[] Compress(byte[] input)
        {
            const int maxDistance = 1 << 13, maxLength = 264;
            var lastSeen = new int[1 << 14];   // position + 1 of the last three bytes with this hash
            var output = new MemoryStream();
            int i = 0, literalsFrom = 0;

            void WriteLiterals(int end)
            {
                while (literalsFrom < end)
                {
                    var count = Math.Min(32, end - literalsFrom);
                    output.WriteByte((byte)(count - 1));
                    output.Write(input, literalsFrom, count);
                    literalsFrom += count;
                }
            }

            while (i + 2 < input.Length)
            {
                var hash = ((input[i] | input[i + 1] << 8 | input[i + 2] << 16) * 506832829 >> 18) & (lastSeen.Length - 1);
                var from = lastSeen[hash] - 1;
                lastSeen[hash] = i + 1;
                if (from < 0 || i - from > maxDistance || input[from] != input[i] || input[from + 1] != input[i + 1] || input[from + 2] != input[i + 2])
                {
                    i++;
                    continue;
                }

                var length = 3;
                while (length < maxLength && i + length < input.Length && input[from + length] == input[i + length]) length++;
                WriteLiterals(i);
                var distance = i - from - 1;
                var code = length - 2;
                output.WriteByte((byte)(Math.Min(code, 7) << 5 | distance >> 8));
                if (code >= 7) output.WriteByte((byte)(code - 7));
                output.WriteByte((byte)distance);
                i += length;
                literalsFrom = i;
            }
            WriteLiterals(input.Length);
            return output.ToArray();
        }
    }
}
