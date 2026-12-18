using System.Collections.Generic;
using System.Text;

namespace Acqo.Creator
{
    public readonly struct AcqoLuaIssue
    {
        public readonly int Line;
        public readonly string Code;
        public readonly string Message;

        public AcqoLuaIssue(int line, string code, string message)
        {
            Line = line;
            Code = code;
            Message = message;
        }

        public override string ToString() => Line > 0 ? $"Line {Line}: {Message}" : Message;
    }

    // Static check shared by the SDK, the game and (by port) the server scanner.
    // It gives early feedback only; the real boundary is the runtime sandbox,
    // whose environment contains AllowedGlobals and nothing else.
    public static class AcqoLuaPolicy
    {
        /// <summary>
        /// False until the game ships its sandboxed Lua interpreter. Until then nothing would run a script, so
        /// the SDK and the server refuse content with Lua instead of accepting scripts that silently do nothing.
        /// Flip together with RUNTIME_AVAILABLE in Tools/creator-worker/acqo_worker/lua_policy.py.
        /// </summary>
        public const bool RuntimeAvailable = false;

        public const int MaxSourceChars = 16 * 1024;
        public const int MaxScriptsPerContent = 32;
        public const int InstructionBudgetPerFrame = 10_000;
        public const int MemoryLimitBytes = 16 * 1024 * 1024;

        public static readonly IReadOnlyCollection<string> AllowedGlobals = new[]
        {
            "acqo", "math", "string", "table", "utf8", "pairs", "ipairs", "next", "select",
            "type", "tostring", "tonumber", "print", "error", "assert", "pcall", "unpack"
        };

        private static readonly HashSet<string> Forbidden = new()
        {
            "os", "io", "debug", "package", "require", "load", "loadstring", "loadfile", "dofile",
            "rawget", "rawset", "rawequal", "rawlen", "setmetatable", "getmetatable", "collectgarbage",
            "coroutine", "_G", "_ENV", "setfenv", "getfenv", "newproxy", "module", "jit", "ffi",
            "xpcall", "dump"
        };

        public static List<AcqoLuaIssue> Check(string source)
        {
            var issues = new List<AcqoLuaIssue>();
            if (string.IsNullOrWhiteSpace(source))
            {
                issues.Add(new AcqoLuaIssue(0, "LUA_EMPTY", "Script is empty."));
                return issues;
            }

            if (source.Length > MaxSourceChars)
                issues.Add(new AcqoLuaIssue(0, "LUA_TOO_LONG", $"Script is longer than {MaxSourceChars:N0} characters."));

            int line = 1;
            int i = 0;
            int n = source.Length;
            var reported = new HashSet<string>();
            while (i < n)
            {
                char c = source[i];
                if (c == '\n') { line++; i++; continue; }

                if (c == '-' && i + 1 < n && source[i + 1] == '-')
                {
                    i += 2;
                    if (TryLongBracket(source, ref i, ref line, out bool closed))
                    {
                        if (!closed)
                            issues.Add(new AcqoLuaIssue(line, "LUA_SYNTAX", "Unclosed comment."));
                        continue;
                    }
                    while (i < n && source[i] != '\n') i++;
                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    int start = line;
                    i++;
                    while (i < n && source[i] != c && source[i] != '\n')
                        i += source[i] == '\\' ? 2 : 1;
                    if (i >= n || source[i] != c)
                        issues.Add(new AcqoLuaIssue(start, "LUA_SYNTAX", "Unclosed string."));
                    i++;
                    continue;
                }

                if (c == '[' && TryLongBracket(source, ref i, ref line, out bool strClosed))
                {
                    if (!strClosed)
                        issues.Add(new AcqoLuaIssue(line, "LUA_SYNTAX", "Unclosed string."));
                    continue;
                }

                if (char.IsLetter(c) || c == '_')
                {
                    int s = i;
                    while (i < n && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) i++;
                    string word = source.Substring(s, i - s);
                    if (Forbidden.Contains(word) && reported.Add(word + ":" + line))
                        issues.Add(new AcqoLuaIssue(line, "LUA_FORBIDDEN", $"'{word}' is not available in the ACQO sandbox."));
                    continue;
                }

                i++;
            }

            return issues;
        }

        // Matches [[...]], [=[...]=] and so on at source[i]. Leaves i after the closing bracket.
        private static bool TryLongBracket(string s, ref int i, ref int line, out bool closed)
        {
            closed = false;
            if (i >= s.Length || s[i] != '[')
                return false;
            int j = i + 1;
            int level = 0;
            while (j < s.Length && s[j] == '=') { level++; j++; }
            if (j >= s.Length || s[j] != '[')
                return false;

            var close = new StringBuilder("]").Append('=', level).Append(']').ToString();
            int end = s.IndexOf(close, j + 1, System.StringComparison.Ordinal);
            int stop = end < 0 ? s.Length : end + close.Length;
            for (int k = i; k < stop; k++)
                if (s[k] == '\n') line++;
            i = stop;
            closed = end >= 0;
            return true;
        }
    }
}
