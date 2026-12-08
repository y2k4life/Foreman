// The Foreman JSON writer's core (application-design.md). Modeled on Utf8Json's JsonWriter
// (https://github.com/neuecc/Utf8Json, Copyright (c) 2017 Yoshifumi Kawai, MIT License): UTF-8 straight into a
// byte[] with an offset, no Span, so it needs nothing beyond .NET Framework / Unity's Mono. Doubles use Utf8Json's
// copy of Google's double-conversion (Json/DoubleConversion, BSD-3-Clause; THIRD-PARTY-NOTICES.md). Changed from Utf8Json:
// - one buffer kept for the life of the writer (Utf8Json rents from its pool per call), copied out once at the end;
// - a comma flag, so code made per class can leave out null properties without knowing which one came first;
// - every control character escaped (Utf8Json writes most of U+0000-U+001F raw: invalid JSON), plus U+007F, U+0085,
//   U+2028, U+2029 as Newtonsoft does; a broken surrogate becomes U+FFFD as Encoding.UTF8 does;
// - NaN and infinities as the strings "NaN", "Infinity", "-Infinity" like Newtonsoft's default (Utf8Json writes
//   bare culture-dependent tokens such as ∞: invalid JSON);
// - integers written with a two-digit table instead of Utf8Json's unrolled goto version.
using System;
using Foreman.Application.Json.DoubleConversion;

namespace Foreman.Application.Json;

/// <summary>
/// Writes JSON as UTF-8 bytes into one buffer it keeps and reuses. Code made per response class calls it in order:
/// <c>StartObject</c>, <c>Name</c> + a value per property, <c>EndObject</c>. Not thread safe: one writer per thread.
/// </summary>
public sealed class JsonByteWriter
{
    private static readonly byte[] s_digitPairs = MakeDigitPairs();
    private static readonly byte[] s_true = { (byte)'t', (byte)'r', (byte)'u', (byte)'e' };
    private static readonly byte[] s_false = { (byte)'f', (byte)'a', (byte)'l', (byte)'s', (byte)'e' };
    private static readonly byte[] s_null = { (byte)'n', (byte)'u', (byte)'l', (byte)'l' };
    private static readonly byte[] s_nan = Ascii("\"NaN\"");
    private static readonly byte[] s_infinity = Ascii("\"Infinity\"");
    private static readonly byte[] s_minusInfinity = Ascii("\"-Infinity\"");

    private byte[] _buffer;
    private int _position;
    private bool _comma;

    public JsonByteWriter(int initialCapacity = 64 * 1024)
    {
        _buffer = new byte[initialCapacity];
    }

    /// <summary>Bytes written so far.</summary>
    public int Length => _position;

    /// <summary>Size of the kept buffer (it only grows, to the largest answer written).</summary>
    public int Capacity => _buffer.Length;

    /// <summary>Starts a new answer in the same buffer.</summary>
    public void Reset()
    {
        _position = 0;
        _comma = false;
    }

    /// <summary>The answer as an exact-size array: the only allocation of a write once the buffer has grown.</summary>
    public byte[] ToArray()
    {
        var result = new byte[_position];
        Buffer.BlockCopy(_buffer, 0, result, 0, _position);
        return result;
    }

    public void StartObject()
    {
        Ensure(2);
        if (_comma)
        {
            _buffer[_position++] = (byte)',';
        }

        _buffer[_position++] = (byte)'{';
        _comma = false;
    }

    public void EndObject()
    {
        Ensure(1);
        _buffer[_position++] = (byte)'}';
        _comma = true;
    }

    public void StartArray()
    {
        Ensure(2);
        if (_comma)
        {
            _buffer[_position++] = (byte)',';
        }

        _buffer[_position++] = (byte)'[';
        _comma = false;
    }

    public void EndArray()
    {
        Ensure(1);
        _buffer[_position++] = (byte)']';
        _comma = true;
    }

    /// <summary>A property name made once by <see cref="EncodeName"/>: <c>"minX":</c>.</summary>
    public void Name(byte[] encodedName)
    {
        Ensure(encodedName.Length + 1);
        if (_comma)
        {
            _buffer[_position++] = (byte)',';
        }

        Buffer.BlockCopy(encodedName, 0, _buffer, _position, encodedName.Length);
        _position += encodedName.Length;
        _comma = false;
    }

    /// <summary>A dictionary key that is text, written as is (escaped).</summary>
    public void Name(string key)
    {
        String(key);
        Ensure(1);
        _buffer[_position++] = (byte)':';
        _comma = false;
    }

    /// <summary>A dictionary key that is a number: <c>"10":</c>.</summary>
    public void Name(long key)
    {
        Ensure(23);
        if (_comma)
        {
            _buffer[_position++] = (byte)',';
        }

        _buffer[_position++] = (byte)'"';
        WriteDigits(key);
        _buffer[_position++] = (byte)'"';
        _buffer[_position++] = (byte)':';
        _comma = false;
    }

    public void Null() => Raw(s_null);

    public void Bool(bool value) => Raw(value ? s_true : s_false);

    /// <summary>Pre-encoded value bytes, such as an enum's <c>"critical"</c> made once.</summary>
    public void Raw(byte[] value)
    {
        Ensure(value.Length + 1);
        if (_comma)
        {
            _buffer[_position++] = (byte)',';
        }

        Buffer.BlockCopy(value, 0, _buffer, _position, value.Length);
        _position += value.Length;
        _comma = true;
    }

    public void Number(long value)
    {
        Ensure(21);
        if (_comma)
        {
            _buffer[_position++] = (byte)',';
        }

        WriteDigits(value);
        _comma = true;
    }

    public void Number(double value)
    {
        if (double.IsNaN(value))
        {
            Raw(s_nan);
            return;
        }

        if (double.IsInfinity(value))
        {
            Raw(value > 0 ? s_infinity : s_minusInfinity);
            return;
        }

        Ensure(33);
        if (_comma)
        {
            _buffer[_position++] = (byte)',';
        }

        // Shortest text that reads back as the same double (Grisu3). Writes into the buffer; may grow it.
        _position += DoubleToStringConverter.GetBytes(ref _buffer, _position, value);
        _comma = true;
    }

    public void String(string? value)
    {
        if (value == null)
        {
            Null();
            return;
        }

        // Worst case: every UTF-16 unit becomes \uXXXX (6 bytes); quotes and a comma.
        Ensure(value.Length * 6 + 3);
        byte[] b = _buffer;
        int n = _position;
        if (_comma)
        {
            b[n++] = (byte)',';
        }

        b[n++] = (byte)'"';
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c < 0x80)
            {
                if (c >= 0x20 && c != '"' && c != '\\' && c != 0x7F)
                {
                    b[n++] = (byte)c;
                    continue;
                }

                b[n++] = (byte)'\\';
                switch (c)
                {
                    case '"':
                        b[n++] = (byte)'"';
                        break;
                    case '\\':
                        b[n++] = (byte)'\\';
                        break;
                    case '\n':
                        b[n++] = (byte)'n';
                        break;
                    case '\r':
                        b[n++] = (byte)'r';
                        break;
                    case '\t':
                        b[n++] = (byte)'t';
                        break;
                    case '\b':
                        b[n++] = (byte)'b';
                        break;
                    case '\f':
                        b[n++] = (byte)'f';
                        break;
                    default:
                        n = WriteUnicodeEscape(b, n, c);
                        break;
                }
            }
            else if (c < 0x800)
            {
                if (c == 0x85)
                {
                    b[n++] = (byte)'\\';
                    n = WriteUnicodeEscape(b, n, c);
                    continue;
                }

                b[n++] = (byte)(0xC0 | (c >> 6));
                b[n++] = (byte)(0x80 | (c & 0x3F));
            }
            else if (c == 0x2028 || c == 0x2029)
            {
                b[n++] = (byte)'\\';
                n = WriteUnicodeEscape(b, n, c);
            }
            else if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                int cp = char.ConvertToUtf32(c, value[++i]);
                b[n++] = (byte)(0xF0 | (cp >> 18));
                b[n++] = (byte)(0x80 | ((cp >> 12) & 0x3F));
                b[n++] = (byte)(0x80 | ((cp >> 6) & 0x3F));
                b[n++] = (byte)(0x80 | (cp & 0x3F));
            }
            else if (char.IsSurrogate(c))
            {
                b[n++] = 0xEF; // a broken surrogate is not text: U+FFFD, as Encoding.UTF8 writes it
                b[n++] = 0xBF;
                b[n++] = 0xBD;
            }
            else
            {
                b[n++] = (byte)(0xE0 | (c >> 12));
                b[n++] = (byte)(0x80 | ((c >> 6) & 0x3F));
                b[n++] = (byte)(0x80 | (c & 0x3F));
            }
        }

        b[n++] = (byte)'"';
        _position = n;
        _comma = true;
    }

    /// <summary>Makes a property name's bytes once (at start-up): <c>"name":</c>, escaped.</summary>
    public static byte[] EncodeName(string name)
    {
        var writer = new JsonByteWriter(name.Length * 6 + 8);
        writer.String(name);
        writer._buffer[writer._position++] = (byte)':';
        return writer.ToArray();
    }

    /// <summary>Makes a fixed value's bytes once, such as an enum name: <c>"critical"</c>.</summary>
    public static byte[] EncodeString(string value)
    {
        var writer = new JsonByteWriter(value.Length * 6 + 8);
        writer.String(value);
        return writer.ToArray();
    }

    private void WriteDigits(long value)
    {
        byte[] b = _buffer;
        ulong v;
        if (value < 0)
        {
            b[_position++] = (byte)'-';
            v = (ulong)(-(value + 1)) + 1; // also right for long.MinValue
        }
        else
        {
            v = (ulong)value;
        }

        int digits = CountDigits(v);
        int n = _position + digits;
        _position = n;
        while (v >= 100)
        {
            ulong q = v / 100;
            int pair = (int)(v - q * 100) * 2;
            v = q;
            b[--n] = s_digitPairs[pair + 1];
            b[--n] = s_digitPairs[pair];
        }

        if (v >= 10)
        {
            int pair = (int)v * 2;
            b[--n] = s_digitPairs[pair + 1];
            b[--n] = s_digitPairs[pair];
        }
        else
        {
            b[--n] = (byte)('0' + (int)v);
        }
    }

    private static int CountDigits(ulong v)
    {
        int digits = 1;
        while (v >= 10000)
        {
            v /= 10000;
            digits += 4;
        }

        return v < 10 ? digits : v < 100 ? digits + 1 : v < 1000 ? digits + 2 : digits + 3;
    }

    private static int WriteUnicodeEscape(byte[] b, int n, char c)
    {
        b[n++] = (byte)'u';
        b[n++] = Hex(c >> 12);
        b[n++] = Hex((c >> 8) & 0xF);
        b[n++] = Hex((c >> 4) & 0xF);
        b[n++] = Hex(c & 0xF);
        return n;
    }

    private static byte Hex(int v) => (byte)(v < 10 ? '0' + v : 'a' + v - 10);

    private void Ensure(int count)
    {
        if (_position + count > _buffer.Length)
        {
            Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, _position + count));
        }
    }

    private static byte[] Ascii(string text)
    {
        var bytes = new byte[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            bytes[i] = (byte)text[i];
        }

        return bytes;
    }

    private static byte[] MakeDigitPairs()
    {
        var pairs = new byte[200];
        for (int i = 0; i < 100; i++)
        {
            pairs[i * 2] = (byte)('0' + i / 10);
            pairs[i * 2 + 1] = (byte)('0' + i % 10);
        }

        return pairs;
    }
}
