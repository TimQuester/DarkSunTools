using DarkSunRE.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DarkSunRE.Services
{
    /// <summary>
    /// Encode/decode DATA record strings with the project's transliteration
    /// table (game glyph -> displayed character for decoding, reverse for
    /// writing).
    /// </summary>
    public static class DataRecordCodec
    {
        public static string Decode(byte[] data, int offset, int length, List<TransliterationRule>? rules)
        {
            var sb = new StringBuilder(length);
            for (int i = 0; i < length; i++)
            {
                byte b = data[offset + i];
                if (b == 0)
                    break;

                char ch = (char)b;
                TransliterationRule? rule = rules?.FirstOrDefault(
                    r => string.Equals(r.From, ch.ToString(), StringComparison.Ordinal));
                sb.Append(rule != null ? rule.To : ch.ToString());
            }
            return sb.ToString();
        }

        public static byte[] Encode(string? text, int capacity, List<TransliterationRule>? rules)
        {
            var raw = new List<byte>(capacity);
            foreach (char ch in text ?? string.Empty)
            {
                TransliterationRule? rule = rules?.FirstOrDefault(
                    r => string.Equals(r.To, ch.ToString(), StringComparison.Ordinal));
                string s = rule != null ? rule.From : ch.ToString();
                foreach (char c in s)
                    raw.Add(c <= 0xFF ? (byte)c : (byte)'?');
            }

            var result = new byte[capacity];
            for (int i = 0; i < Math.Min(raw.Count, capacity); i++)
                result[i] = raw[i];
            return result;
        }
    }
}
