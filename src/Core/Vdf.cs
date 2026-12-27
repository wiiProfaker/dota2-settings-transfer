using System;
using System.Collections.Generic;
using System.Text;

namespace DotaSettings.Core
{
    /// <summary>Узел текстового файла Valve (VDF): либо значение, либо вложенные узлы.</summary>
    public sealed class VdfNode
    {
        public readonly string Value;
        public readonly IDictionary<string, VdfNode> Children;

        public VdfNode(string value, IDictionary<string, VdfNode> children)
        {
            Value = value;
            Children = children;
        }

        /// <summary>Возвращает вложенный узел или null, если пути нет.</summary>
        public VdfNode Find(params string[] path)
        {
            VdfNode node = this;
            foreach (string name in path)
            {
                VdfNode next;
                if (node.Children == null || !node.Children.TryGetValue(name, out next)) return null;
                node = next;
            }
            return node;
        }

        public string FindValue(params string[] path)
        {
            VdfNode node = Find(path);
            return node == null ? null : node.Value;
        }
    }

    public static class VdfReader
    {
        private const int MaxDepth = 64;

        public static VdfNode Parse(string text)
        {
            int position = 0;
            return new VdfNode(null, ReadChildren(text, ref position, 0));
        }

        private static IDictionary<string, VdfNode> ReadChildren(string text, ref int position, int depth)
        {
            if (depth > MaxDepth) throw new FormatException("Слишком глубокая вложенность файла VDF.");

            var children = new Dictionary<string, VdfNode>(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                SkipBlank(text, ref position);
                if (position >= text.Length) return children;
                if (text[position] == '}')
                {
                    position++;
                    return children;
                }

                string key = ReadToken(text, ref position);
                SkipBlank(text, ref position);
                if (position >= text.Length) return children;

                if (text[position] == '{')
                {
                    position++;
                    children[key] = new VdfNode(null, ReadChildren(text, ref position, depth + 1));
                }
                else
                {
                    children[key] = new VdfNode(ReadToken(text, ref position), null);
                }
            }
        }

        private static void SkipBlank(string text, ref int position)
        {
            while (position < text.Length)
            {
                if (char.IsWhiteSpace(text[position]) || text[position] == '\uFEFF')
                {
                    position++;
                }
                else if (text[position] == '/' && position + 1 < text.Length && text[position + 1] == '/')
                {
                    while (position < text.Length && text[position] != '\n') position++;
                }
                else
                {
                    return;
                }
            }
        }

        private static string ReadToken(string text, ref int position)
        {
            return text[position] == '"'
                ? ReadQuoted(text, ref position)
                : ReadBare(text, ref position);
        }

        private static string ReadQuoted(string text, ref int position)
        {
            var token = new StringBuilder();
            position++;
            while (position < text.Length && text[position] != '"')
            {
                bool isEscape = text[position] == '\\' && position + 1 < text.Length;
                if (isEscape) position++;
                token.Append(isEscape ? Unescape(text[position]) : text[position]);
                position++;
            }
            position++;
            return token.ToString();
        }

        private static char Unescape(char symbol)
        {
            if (symbol == 'n') return '\n';
            if (symbol == 't') return '\t';
            return symbol;
        }

        private static string ReadBare(string text, ref int position)
        {
            int start = position;
            while (position < text.Length && !char.IsWhiteSpace(text[position])
                   && text[position] != '{' && text[position] != '}' && text[position] != '"')
            {
                position++;
            }
            if (position == start) position++;
            return text.Substring(start, position - start);
        }
    }
}
