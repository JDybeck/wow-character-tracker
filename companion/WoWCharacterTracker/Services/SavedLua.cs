using System.Buffers;
using System.Globalization;
using System.Text;
using MoonSharp.Interpreter;

namespace WoWCharacterTracker.Services;

// Reads a saved file (SavedVariables) as the data it is: `Name = value` lines, where a value is a string,
// a number, true, false, nil or a table of those. The game never writes anything else. Running
// the file as a Lua program (MoonSharp) gives the same tables, but compiles every value to bytecode first:
// about six times slower, with some 35 MB of memory for a 600 KB file, on every /reload and logout.
// Equal strings (the same field names, realm and class in every event) are one string here.
static class SavedLua
{
    const int MaxDepth = 100;

    // The file's globals, or null when it has anything this doesn't read (an expression, a rare
    // escape, a file cut short): the caller then runs it as Lua, which also says what's wrong with it.
    public static Table? TryRead(string text)
    {
        var reader = new Reader(text);
        var globals = new Table(null);
        while (true)
        {
            if (!reader.Skip()) return null;
            if (reader.AtEnd) return globals;
            if (reader.Name() is not { } name || !reader.Skip() || !reader.Take('=') || reader.Value(0) is not { } value) return null;
            globals.Set(name, value);
        }
    }

    ref struct Reader(string text)
    {
        static readonly SearchValues<char> StringStops = SearchValues.Create("\"\\\n\r");
        readonly ReadOnlySpan<char> s = text;
        readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> known = new HashSet<string>(StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();
        int at = 0;

        public readonly bool AtEnd => at >= s.Length;

        // Past spaces and `-- comments`. False at a block comment, which the game doesn't write.
        public bool Skip()
        {
            while (at < s.Length)
            {
                if (s[at] is ' ' or '\t' or '\r' or '\n') at++;
                else if (s[at] == '-' && at + 1 < s.Length && s[at + 1] == '-')
                {
                    if (at + 2 < s.Length && s[at + 2] == '[' && at + 3 < s.Length && s[at + 3] is '[' or '=') return false;
                    var end = s[at..].IndexOf('\n');
                    at = end < 0 ? s.Length : at + end + 1;
                }
                else break;
            }
            return true;
        }

        public bool Take(char c)
        {
            if (at >= s.Length || s[at] != c) return false;
            at++;
            return true;
        }

        string Shared(ReadOnlySpan<char> value)
        {
            if (known.TryGetValue(value, out var had)) return had;
            known.Add(value);
            return known.TryGetValue(value, out had) ? had : value.ToString();
        }

        ReadOnlySpan<char> Word()
        {
            var from = at;
            while (at < s.Length && (char.IsAsciiLetterOrDigit(s[at]) || s[at] == '_')) at++;
            return s[from..at];
        }

        public string? Name()
        {
            if (at >= s.Length || char.IsAsciiDigit(s[at])) return null;
            return Word() is { Length: > 0 } word && word is not ("true" or "false" or "nil" or "local" or "return" or "function") ? Shared(word) : null;
        }

        // The value from here on, or null when it isn't plain data.
        public DynValue? Value(int depth)
        {
            if (!Skip() || at >= s.Length) return null;
            switch (s[at])
            {
                case '"': return String() is { } text ? DynValue.NewString(text) : null;
                case '{': return depth < MaxDepth && Fields(depth + 1) is { } table ? DynValue.NewTable(table) : null;
                case '-' or (>= '0' and <= '9'): return Number() is { } number ? DynValue.NewNumber(number) : null;
                default:
                    return Word() switch { "true" => DynValue.True, "false" => DynValue.False, "nil" => DynValue.Nil, _ => null };
            }
        }

        double? Number()
        {
            var from = at++;
            while (at < s.Length && (char.IsAsciiLetterOrDigit(s[at]) || s[at] is '.' or '#' || s[at] is '+' or '-' && s[at - 1] is 'e' or 'E')) at++;
            return double.TryParse(s[from..at], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var n) ? n : null;
        }

        string? String()
        {
            var from = ++at;
            StringBuilder? built = null; // only for a string with an escape in it
            while (true)
            {
                var stop = s[at..].IndexOfAny(StringStops);
                if (stop < 0) return null;
                var part = s.Slice(at, stop);
                at += stop;
                if (s[at] == '"')
                {
                    at++;
                    return built is null ? Shared(s[from..(at - 1)]) : built.Append(part).ToString();
                }
                if (s[at] != '\\' || at + 1 >= s.Length) return null;
                (built ??= new()).Append(part);
                var c = s[at + 1];
                at += 2;
                if (char.IsAsciiDigit(c)) // \ddd
                {
                    var code = c - '0';
                    for (var i = 0; i < 2 && at < s.Length && char.IsAsciiDigit(s[at]); i++) code = code * 10 + s[at++] - '0';
                    built.Append((char)code);
                }
                else if (c switch { 'n' => '\n', 'r' => '\r', 't' => '\t', '"' => '"', '\\' => '\\', _ => '\0' } is var plain and not '\0') built.Append(plain);
                else return null;
            }
        }

        // { ["key"] = value, [1] = value, key = value, value, -- [1] ... }
        Table? Fields(int depth)
        {
            at++;
            var table = new Table(null);
            var next = 0;
            while (true)
            {
                if (!Skip() || at >= s.Length) return null;
                if (Take('}')) return table;
                if (Take('['))
                {
                    if (Value(MaxDepth) is not { Type: DataType.String or DataType.Number } key || !Skip() || !Take(']') || !Skip() || !Take('=')
                        || Value(depth) is not { } value) return null;
                    table.Set(key, value);
                }
                else
                {
                    var from = at;
                    if (Name() is { } name)
                    {
                        if (!Skip() || !Take('=') || Value(depth) is not { } value) return null;
                        table.Set(name, value);
                    }
                    else
                    {
                        at = from;
                        if (Value(depth) is not { } value) return null;
                        table.Set(++next, value);
                    }
                }
                if (!Skip() || at >= s.Length) return null;
                if (!Take(',') && !Take(';') && s[at] != '}') return null;
            }
        }
    }
}
