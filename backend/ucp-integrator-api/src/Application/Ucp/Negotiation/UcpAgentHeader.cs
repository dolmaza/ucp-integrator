using System.Text;

namespace UcpIntegrator.Application.Ucp.Negotiation;

/// <summary>
/// The <c>UCP-Agent</c> request header, an RFC 8941 Dictionary such as <c>profile="https://agent.example/ucp"</c>.
/// A <c>version</c> parameter or member, when present, names the agent's protocol version up front.
/// </summary>
public sealed record UcpAgentHeader(string Profile, string? Version)
{
    public static bool TryParse(string? header, out UcpAgentHeader? parsed)
    {
        parsed = null;
        if (string.IsNullOrWhiteSpace(header) || !StructuredDictionary.TryParse(header, out var members))
        {
            return false;
        }

        if (!members.TryGetValue("profile", out var profile) || profile.Value is not string profileUrl)
        {
            return false;
        }

        var version = profile.Parameters.GetValueOrDefault("version") as string
                      ?? (members.TryGetValue("version", out var member) ? member.Value as string : null);
        parsed = new UcpAgentHeader(profileUrl, version);
        return true;
    }

    /// <summary>Just enough of RFC 8941 §4.2 to read dictionaries of strings, tokens, numbers and booleans.</summary>
    private static class StructuredDictionary
    {
        public static bool TryParse(string input, out Dictionary<string, Member> members)
        {
            members = new Dictionary<string, Member>(StringComparer.Ordinal);
            var position = 0;
            SkipSpaces(input, ref position);
            while (position < input.Length)
            {
                if (!TryKey(input, ref position, out var key))
                {
                    return false;
                }

                object value = true;
                if (position < input.Length && input[position] == '=')
                {
                    position++;
                    if (!TryBareItem(input, ref position, out value))
                    {
                        return false;
                    }
                }

                var parameters = new Dictionary<string, object>(StringComparer.Ordinal);
                while (position < input.Length && input[position] == ';')
                {
                    position++;
                    SkipSpaces(input, ref position);
                    if (!TryKey(input, ref position, out var name))
                    {
                        return false;
                    }

                    object parameter = true;
                    if (position < input.Length && input[position] == '=')
                    {
                        position++;
                        if (!TryBareItem(input, ref position, out parameter))
                        {
                            return false;
                        }
                    }

                    parameters[name] = parameter;
                }

                members[key] = new Member(value, parameters);
                SkipSpaces(input, ref position);
                if (position == input.Length)
                {
                    return true;
                }

                if (input[position] != ',')
                {
                    return false;
                }

                position++;
                SkipSpaces(input, ref position);
                if (position == input.Length)
                {
                    return false;
                }
            }

            return members.Count > 0;
        }

        private static void SkipSpaces(string input, ref int position)
        {
            while (position < input.Length && input[position] is ' ' or '\t')
            {
                position++;
            }
        }

        private static bool TryKey(string input, ref int position, out string key)
        {
            var start = position;
            if (position >= input.Length || !(char.IsAsciiLetterLower(input[position]) || input[position] == '*'))
            {
                key = string.Empty;
                return false;
            }

            while (position < input.Length && (char.IsAsciiLetterLower(input[position]) || char.IsAsciiDigit(input[position])
                                               || input[position] is '_' or '-' or '.' or '*'))
            {
                position++;
            }

            key = input[start..position];
            return true;
        }

        private static bool TryBareItem(string input, ref int position, out object value)
        {
            value = string.Empty;
            if (position >= input.Length)
            {
                return false;
            }

            switch (input[position])
            {
                case '"':
                    return TryString(input, ref position, out value);
                case '?':
                    if (position + 1 < input.Length && input[position + 1] is '0' or '1')
                    {
                        value = input[position + 1] == '1';
                        position += 2;
                        return true;
                    }

                    return false;
                case var c when c == '-' || char.IsAsciiDigit(c):
                    var start = position;
                    position++;
                    while (position < input.Length && (char.IsAsciiDigit(input[position]) || input[position] == '.'))
                    {
                        position++;
                    }

                    value = new BareItem(input[start..position]);
                    return true;
                case var c when char.IsAsciiLetter(c) || c == '*':
                    var tokenStart = position;
                    while (position < input.Length && input[position] is not (',' or ';' or ' ' or '\t'))
                    {
                        position++;
                    }

                    value = new BareItem(input[tokenStart..position]);
                    return true;
                default:
                    return false;
            }
        }

        private static bool TryString(string input, ref int position, out object value)
        {
            var builder = new StringBuilder();
            position++;
            while (position < input.Length)
            {
                var c = input[position++];
                if (c == '\\')
                {
                    if (position >= input.Length || input[position] is not ('"' or '\\'))
                    {
                        break;
                    }

                    builder.Append(input[position++]);
                }
                else if (c == '"')
                {
                    value = builder.ToString();
                    return true;
                }
                else if (c is < ' ' or > '~')
                {
                    break;
                }
                else
                {
                    builder.Append(c);
                }
            }

            value = string.Empty;
            return false;
        }
    }

    private sealed record Member(object Value, IReadOnlyDictionary<string, object> Parameters);

    /// <summary>A token or number: kept apart from strings, since the profile and version must be sf-strings.</summary>
    private sealed record BareItem(string Text);
}
