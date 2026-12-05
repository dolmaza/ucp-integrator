using System.Globalization;
using System.Text;

namespace UcpIntegrator.Application.Ucp.Http;

/// <summary>
/// RFC 8941 Structured Field Values: the dictionaries <c>UCP-Agent</c>, <c>Signature-Input</c>, <c>Signature</c>,
/// <c>Signature-Agent</c> and <c>Content-Digest</c> are written in, and the serialization RFC 9421 signs over.
/// </summary>
public static class StructuredFields
{
    private const int MaxIntegerDigits = 15;

    /// <summary>Parses a Dictionary (§4.2.2). A key that repeats keeps its first position and its last value.</summary>
    public static bool TryParseDictionary(string? input, out OrderedDictionary<string, SfItem> members)
    {
        members = new OrderedDictionary<string, SfItem>(StringComparer.Ordinal);
        if (input is null)
        {
            return false;
        }

        var reader = new Reader(input.Trim(' '));
        while (!reader.AtEnd)
        {
            if (!reader.TryKey(out var key))
            {
                return false;
            }

            SfItem member;
            if (reader.Peek == '=')
            {
                reader.Advance();
                if (!reader.TryItemOrInnerList(out member))
                {
                    return false;
                }
            }
            else
            {
                if (!reader.TryParameters(out var parameters))
                {
                    return false;
                }

                member = new SfItem(true, parameters);
            }

            members[key] = member;
            reader.SkipOptionalWhitespace();
            if (reader.AtEnd)
            {
                return true;
            }

            if (reader.Peek != ',')
            {
                return false;
            }

            reader.Advance();
            reader.SkipOptionalWhitespace();
            if (reader.AtEnd)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Parses a single Item or Inner List with its parameters, such as one Signature-Input member value.</summary>
    public static bool TryParseItem(string? input, out SfItem item)
    {
        item = new SfItem(false);
        if (input is null)
        {
            return false;
        }

        var reader = new Reader(input.Trim(' '));
        return reader.TryItemOrInnerList(out item) && reader.AtEnd;
    }

    /// <summary>Serializes an item or inner list with its parameters (§4.1).</summary>
    public static string Serialize(SfItem item)
    {
        var builder = new StringBuilder();
        Write(builder, item);
        return builder.ToString();
    }

    public static string SerializeDictionary(IEnumerable<KeyValuePair<string, SfItem>> members)
    {
        var builder = new StringBuilder();
        foreach (var (key, member) in members)
        {
            if (builder.Length > 0)
            {
                builder.Append(", ");
            }

            builder.Append(key);
            if (member.Value is true)
            {
                WriteParameters(builder, member.Parameters);
            }
            else
            {
                builder.Append('=');
                Write(builder, member);
            }
        }

        return builder.ToString();
    }

    private static void Write(StringBuilder builder, SfItem item)
    {
        if (item.InnerList is { } list)
        {
            builder.Append('(');
            for (var i = 0; i < list.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append(' ');
                }

                Write(builder, list[i]);
            }

            builder.Append(')');
        }
        else
        {
            WriteBareItem(builder, item.Value);
        }

        WriteParameters(builder, item.Parameters);
    }

    private static void WriteParameters(StringBuilder builder, IReadOnlyDictionary<string, object> parameters)
    {
        foreach (var (key, value) in parameters)
        {
            builder.Append(';').Append(key);
            if (value is not true)
            {
                builder.Append('=');
                WriteBareItem(builder, value);
            }
        }
    }

    private static void WriteBareItem(StringBuilder builder, object value)
    {
        switch (value)
        {
            case string text:
                builder.Append('"');
                foreach (var c in text)
                {
                    if (c is '"' or '\\')
                    {
                        builder.Append('\\');
                    }

                    builder.Append(c);
                }

                builder.Append('"');
                break;
            case SfToken token:
                builder.Append(token.Value);
                break;
            case long integer:
                builder.Append(integer.ToString(CultureInfo.InvariantCulture));
                break;
            case decimal number:
                var rounded = Math.Round(number, 3, MidpointRounding.ToEven);
                var text2 = rounded.ToString("0.0##", CultureInfo.InvariantCulture);
                builder.Append(text2);
                break;
            case bool flag:
                builder.Append(flag ? "?1" : "?0");
                break;
            case byte[] bytes:
                builder.Append(':').Append(Convert.ToBase64String(bytes)).Append(':');
                break;
            default:
                throw new ArgumentException($"{value.GetType().Name} is not a structured field bare item.", nameof(value));
        }
    }

    private ref struct Reader(string input)
    {
        private readonly string _input = input;
        private int _position;

        public readonly bool AtEnd => _position >= _input.Length;

        public readonly char Peek => AtEnd ? '\0' : _input[_position];

        public void Advance() => _position++;

        public void SkipOptionalWhitespace()
        {
            while (!AtEnd && Peek is ' ' or '\t')
            {
                _position++;
            }
        }

        private void SkipSpaces()
        {
            while (!AtEnd && Peek == ' ')
            {
                _position++;
            }
        }

        public bool TryKey(out string key)
        {
            key = string.Empty;
            if (AtEnd || !(char.IsAsciiLetterLower(Peek) || Peek == '*'))
            {
                return false;
            }

            var start = _position;
            while (!AtEnd && (char.IsAsciiLetterLower(Peek) || char.IsAsciiDigit(Peek) || Peek is '_' or '-' or '.' or '*'))
            {
                _position++;
            }

            key = _input[start.._position];
            return true;
        }

        public bool TryItemOrInnerList(out SfItem item)
        {
            item = new SfItem(false);
            if (Peek == '(')
            {
                return TryInnerList(out item);
            }

            if (!TryBareItem(out var value) || !TryParameters(out var parameters))
            {
                return false;
            }

            item = new SfItem(value, parameters);
            return true;
        }

        private bool TryInnerList(out SfItem item)
        {
            item = new SfItem(false);
            _position++;
            List<SfItem> items = [];
            while (!AtEnd)
            {
                SkipSpaces();
                if (Peek == ')')
                {
                    _position++;
                    if (!TryParameters(out var listParameters))
                    {
                        return false;
                    }

                    item = new SfItem(items.AsReadOnly(), listParameters);
                    return true;
                }

                if (!TryBareItem(out var value) || !TryParameters(out var parameters))
                {
                    return false;
                }

                items.Add(new SfItem(value, parameters));
                if (AtEnd || Peek is not (' ' or ')'))
                {
                    return false;
                }
            }

            return false;
        }

        public bool TryParameters(out IReadOnlyDictionary<string, object> parameters)
        {
            var collected = new OrderedDictionary<string, object>(StringComparer.Ordinal);
            parameters = collected;
            while (Peek == ';')
            {
                _position++;
                SkipSpaces();
                if (!TryKey(out var key))
                {
                    return false;
                }

                object value = true;
                if (Peek == '=')
                {
                    _position++;
                    if (!TryBareItem(out value))
                    {
                        return false;
                    }
                }

                collected[key] = value;
            }

            return true;
        }

        private bool TryBareItem(out object value)
        {
            value = false;
            if (AtEnd)
            {
                return false;
            }

            var c = Peek;
            if (c == '-' || char.IsAsciiDigit(c))
            {
                return TryNumber(out value);
            }

            return c switch
            {
                '"' => TryString(out value),
                ':' => TryBytes(out value),
                '?' => TryBoolean(out value),
                _ when char.IsAsciiLetter(c) || c == '*' => TryToken(out value),
                _ => false,
            };
        }

        private bool TryNumber(out object value)
        {
            value = 0L;
            var start = _position;
            if (Peek == '-')
            {
                _position++;
            }

            var digitsStart = _position;
            var isDecimal = false;
            while (!AtEnd)
            {
                var c = Peek;
                if (char.IsAsciiDigit(c))
                {
                    _position++;
                }
                else if (c == '.' && !isDecimal)
                {
                    if (_position - digitsStart > 12)
                    {
                        return false;
                    }

                    isDecimal = true;
                    _position++;
                }
                else
                {
                    break;
                }

                if (_position - digitsStart > (isDecimal ? 16 : MaxIntegerDigits))
                {
                    return false;
                }
            }

            var text = _input[start.._position];
            if (_position == digitsStart || text.EndsWith('.'))
            {
                return false;
            }

            if (!isDecimal)
            {
                value = long.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                return true;
            }

            if (text.Length - text.IndexOf('.') - 1 > 3)
            {
                return false;
            }

            value = decimal.Parse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            return true;
        }

        private bool TryString(out object value)
        {
            value = string.Empty;
            _position++;
            var builder = new StringBuilder();
            while (!AtEnd)
            {
                var c = _input[_position++];
                if (c == '\\')
                {
                    if (AtEnd || Peek is not ('"' or '\\'))
                    {
                        return false;
                    }

                    builder.Append(_input[_position++]);
                }
                else if (c == '"')
                {
                    value = builder.ToString();
                    return true;
                }
                else if (c is < ' ' or > '~')
                {
                    return false;
                }
                else
                {
                    builder.Append(c);
                }
            }

            return false;
        }

        private bool TryToken(out object value)
        {
            var start = _position;
            _position++;
            while (!AtEnd && (IsTokenChar(Peek) || Peek is ':' or '/'))
            {
                _position++;
            }

            value = new SfToken(_input[start.._position]);
            return true;
        }

        private bool TryBytes(out object value)
        {
            value = Array.Empty<byte>();
            _position++;
            var end = _input.IndexOf(':', _position);
            if (end < 0)
            {
                return false;
            }

            var encoded = _input[_position..end];
            _position = end + 1;
            if (encoded.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '+' or '/' or '=')))
            {
                return false;
            }

            try
            {
                value = Convert.FromBase64String(encoded);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        private bool TryBoolean(out object value)
        {
            value = false;
            _position++;
            if (AtEnd || Peek is not ('0' or '1'))
            {
                return false;
            }

            value = Peek == '1';
            _position++;
            return true;
        }

        private static bool IsTokenChar(char c) =>
            char.IsAsciiLetterOrDigit(c) || c is '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~';
    }
}
