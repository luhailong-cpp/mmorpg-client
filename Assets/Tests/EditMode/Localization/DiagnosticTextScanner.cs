using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MmorpgClient.Tests.EditMode.Localization
{
    /// <summary>
    /// 在客户端源码里找出写进诊断日志、异常文案和校验问题描述的中文与本地化文本；
    /// 也列出源码里所有含中文的字面量，供「玩家文字走本地化表」的检查用（PlayerTextLiteralTests）。
    /// 只拆词元、不编译，Unity EditMode 和离线测试脚本都能跑；哪些写法它看不见，
    /// 见 Docs/rules/naming-and-boundaries.md「中文协作与英文日志约定」。
    /// </summary>
    internal sealed class DiagnosticTextScanner
    {
        // 中文标点、汉字和全角字符。
        private static readonly Regex Chinese = new Regex(
            "[　-〿㐀-䶿一-鿿豈-﫿＀-￯]");

        // 按名字认出的日志出口：Log、_log、OnLog、LogWarn、Trace、Diagnose 等，加上约定的 _error 委托。
        private static readonly Regex LogMethodName = new Regex(
            @"^((_|_?[Oo]n)?([Ll]og|[Tt]race|[Dd]iagnose)([A-Z]\w*)?|_error)$");

        // UiText 里返回界面文本的方法；UiText.CurrentLanguage 之类不算。
        private static readonly Regex LocalizedTextMethod = new Regex("^(Get|TryGet|Format|Resolve)");

        // 只在编辑器检视面板里显示说明文字的特性。
        private static readonly HashSet<string> EditorOnlyAttributes = new HashSet<string> { "Tooltip", "Header" };

        // 后面同样跟着括号和大括号，但不是方法声明。
        private static readonly HashSet<string> NotMethodNames = new HashSet<string>
        {
            "if", "for", "foreach", "while", "switch", "using", "lock", "fixed", "catch", "when", "new",
        };

        private readonly List<SourceFile> _files;
        private readonly ILookup<string, Method> _methodsByName;

        private DiagnosticTextScanner(IEnumerable<(string Path, string Source)> sources)
        {
            _files = sources.Select(source => new SourceFile(source.Path, source.Source)).ToList();
            _methodsByName = _files.SelectMany(file => file.Methods).ToLookup(method => method.Name);
        }

        internal static List<Finding> Scan(IEnumerable<(string Path, string Source)> sources)
        {
            var scanner = new DiagnosticTextScanner(sources);
            scanner.MarkDiagnosticParameters();
            return scanner.FindLocalizedDiagnostics();
        }

        /// <summary>含中文的字符串和字符字面量，逐个给出位置；注释和 [Tooltip("…")] 这类只给编辑器看的特性参数不算。</summary>
        internal static IEnumerable<(string Path, int Line, string Literal)> ChineseLiterals(IEnumerable<(string Path, string Source)> sources)
        {
            foreach ((string path, string source) in sources)
            {
                List<Token> tokens = Lexer.Tokenize(source);
                for (int index = 0; index < tokens.Count; index++)
                {
                    string literal = tokens[index].Literal;
                    if (literal != null && Chinese.IsMatch(literal) && !IsEditorAttributeArgument(tokens, index))
                        yield return (path, tokens[index].Line, literal);
                }
            }
        }

        // [Tooltip("…")] 与 [Header("…"), Tooltip("…")]：字面量前面依次是左括号、特性名、[ 或逗号。
        private static bool IsEditorAttributeArgument(List<Token> tokens, int index) =>
            index >= 3 && tokens[index - 1].Symbol == '(' && EditorOnlyAttributes.Contains(tokens[index - 2].Identifier) &&
            (tokens[index - 3].Symbol == '[' || tokens[index - 3].Symbol == ',');

        // 方法把自己的字符串参数写进日志或异常，调用它就等于写日志。一层层往外传，直到不再有新的参数。
        private void MarkDiagnosticParameters()
        {
            bool changed;
            do
            {
                changed = false;
                foreach (SourceFile file in _files)
                foreach (Method method in file.Methods.Where(candidate => candidate.StringParameters.Count > 0))
                foreach (Call call in file.Calls.Where(method.Contains))
                foreach (int token in DiagnosticTokens(file, call))
                    if (file.PassesValue(token) && method.StringParameters.Contains(file.At(token).Identifier))
                        changed |= method.DiagnosticParameters.Add(file.At(token).Identifier);
            }
            while (changed);
        }

        private List<Finding> FindLocalizedDiagnostics()
        {
            var findings = new List<Finding>();
            foreach (SourceFile file in _files)
            {
                var reported = new HashSet<int>(); // 嵌套的调用会重复经过同一个词元
                foreach (Call call in file.Calls)
                {
                    HashSet<string> localizedVariables = null;
                    foreach (int token in DiagnosticTokens(file, call))
                    {
                        localizedVariables ??= file.LocalizedVariablesBefore(call);
                        if (!file.CarriesLocalizedText(token, localizedVariables) || !reported.Add(token)) continue;
                        string callee = call.Receiver == null ? call.Name : call.Receiver + "." + call.Name;
                        string text = file.At(token).Literal ?? file.At(token).Identifier;
                        findings.Add(new Finding(file.Path, file.At(token).Line, callee, text));
                    }
                }
            }
            return findings;
        }

        // 这次调用里会写进日志、异常或校验问题的参数，逐个给出词元下标。
        private IEnumerable<int> DiagnosticTokens(SourceFile file, Call call)
        {
            List<Method> declarations = DeclarationsOf(file, call);
            for (int position = 0; position < call.Arguments.Count; position++)
            {
                (string name, int start, int end) = call.Arguments[position];
                if (!call.IsDiagnostic && !declarations.Any(method => method.LogsArgument(name, position))) continue;
                for (int token = start; token < end; token++) yield return token;
            }
        }

        // 词元里没有类型信息：先认同一个类里的声明；没有时，只有写明了对象、且全仓只有一个类声明过这个名字，才认那一个。
        private List<Method> DeclarationsOf(SourceFile file, Call call)
        {
            List<Method> sameName = _methodsByName[call.Name].ToList();
            List<Method> sameClass = sameName.FindAll(method => method.ClassName == file.ClassName);
            bool declaredInOneClass = sameName.Select(method => method.ClassName).Distinct().Count() == 1;
            return sameClass.Count == 0 && call.Receiver != null && declaredInOneClass ? sameName : sameClass;
        }

        internal readonly struct Finding
        {
            internal readonly string Path;
            internal readonly string Callee;
            private readonly int _line;
            private readonly string _text;

            internal Finding(string path, int line, string callee, string text)
            {
                Path = path;
                _line = line;
                Callee = callee;
                _text = text;
            }

            public override string ToString() => $"{Path}:{_line} {Callee}: {_text}";
        }

        // 一个词元是标识符、字面量自己的文字、单个符号三者之一。
        private readonly struct Token
        {
            internal readonly int Line;
            internal readonly string Identifier;
            internal readonly string Literal;
            internal readonly char Symbol;

            internal Token(int line, string identifier = null, string literal = null, char symbol = '\0')
            {
                Line = line;
                Identifier = identifier;
                Literal = literal;
                Symbol = symbol;
            }
        }

        private sealed class Call
        {
            internal int Open;          // 左括号的下标
            internal string Receiver;   // 「对象.方法」里的对象，没写就是 null
            internal string Name;
            internal bool IsDiagnostic; // 所有参数都写进日志、异常或校验问题
            internal List<(string Name, int Start, int End)> Arguments;
        }

        private sealed class Method
        {
            internal string ClassName;
            internal string Name;
            internal int BodyStart;
            internal int BodyEnd;
            internal readonly List<string> Parameters = new List<string>();
            internal readonly HashSet<string> StringParameters = new HashSet<string>();
            internal readonly HashSet<string> DiagnosticParameters = new HashSet<string>();

            internal bool Contains(Call call) => call.Open >= BodyStart && call.Open < BodyEnd;

            internal bool LogsArgument(string argumentName, int position) =>
                DiagnosticParameters.Count > 0 &&
                DiagnosticParameters.Contains(argumentName ?? Parameters[Math.Min(position, Parameters.Count - 1)]);
        }

        private sealed class SourceFile
        {
            internal readonly string Path;
            internal readonly string ClassName;
            internal readonly List<Call> Calls;
            internal readonly List<Method> Methods;
            private readonly List<Token> _tokens;

            internal SourceFile(string path, string source)
            {
                Path = path;
                // 分部类按「类名.用途.cs」拆文件，所以同目录、第一个点之前同名的文件就是同一个类。
                ClassName = path.Substring(0, path.IndexOf('.', path.LastIndexOf('/') + 1));
                _tokens = Lexer.Tokenize(source);
                Calls = FindCalls();
                Methods = FindMethods();
            }

            internal Token At(int index) => index >= 0 && index < _tokens.Count ? _tokens[index] : default;

            internal bool CarriesLocalizedText(int index, HashSet<string> localizedVariables) =>
                IsLocalizedText(index) || PassesValue(index) && localizedVariables.Contains(At(index).Identifier);

            private bool IsLocalizedText(int index) =>
                At(index).Literal != null
                    ? Chinese.IsMatch(At(index).Literal)
                    : At(index).Identifier == "UiText" && At(index + 1).Symbol == '.' &&
                      LocalizedTextMethod.IsMatch(At(index + 2).Identifier ?? "") && !IsComparison(index - 2);

            // 变量的值会带走：成员名、nameof(变量) 和 ==、!= 两边的变量都不算。
            internal bool PassesValue(int index) =>
                At(index).Identifier != null && At(index - 1).Symbol != '.' &&
                !(At(index - 1).Symbol == '(' && At(index - 2).Identifier == "nameof") &&
                !IsComparison(index - 2) && !IsComparison(index + 1);

            private bool IsComparison(int index) =>
                (At(index).Symbol == '=' || At(index).Symbol == '!') && At(index + 1).Symbol == '=';

            // 同一个方法里、这次调用之前，用中文或本地化文本赋过值的变量。
            internal HashSet<string> LocalizedVariablesBefore(Call call)
            {
                var variables = new HashSet<string>();
                foreach (Method method in Methods.Where(candidate => candidate.Contains(call)))
                for (int index = method.BodyStart; index < call.Open; index++)
                {
                    bool isAssignment = At(index).Identifier != null && At(index - 1).Symbol != '.' &&
                        At(index + 1).Symbol == '=' && At(index + 2).Symbol != '=' && At(index + 2).Symbol != '>';
                    if (!isAssignment) continue;
                    int start = index + 2;
                    if (Enumerable.Range(start, EndOfExpression(start) - start).Any(value => CarriesLocalizedText(value, variables)))
                        variables.Add(At(index).Identifier);
                }
                return variables;
            }

            // 名字后面跟着左括号就算一次调用。方法声明也会混进来，它的括号里只有参数表，没有文本。
            private List<Call> FindCalls()
            {
                var calls = new List<Call>();
                for (int open = 1; open < _tokens.Count; open++)
                {
                    if (At(open).Symbol != '(' || At(open - 1).Identifier == null) continue;

                    // 从右往左收「对象.方法」这串名字；a?.b 和 a!.b 当成 a.b，说不出名字的对象记成空串。
                    int first = open - 1;
                    var names = new List<string> { At(first).Identifier };
                    while (At(first - 1).Symbol == '.' && names[names.Count - 1] != "")
                    {
                        first -= 2;
                        while (At(first).Symbol == '?' || At(first).Symbol == '!') first--;
                        names.Add(At(first).Identifier ?? "");
                    }
                    if (names.Count > 1 && names[0] == "Invoke") names.RemoveAt(0); // 委托的 X?.Invoke(…) 就是调用 X

                    string name = names[0];
                    string receiver = names.Count > 1 ? names[1] : null;
                    bool isConstruction = At(first - 1).Identifier == "new";
                    calls.Add(new Call
                    {
                        Open = open,
                        Receiver = receiver,
                        Name = name,
                        IsDiagnostic = isConstruction
                            ? name.EndsWith("Exception", StringComparison.Ordinal) || name.EndsWith("Issue", StringComparison.Ordinal)
                            : receiver == "Debug" || LogMethodName.IsMatch(name),
                        Arguments = SplitByComma(open, countAngleBrackets: false)
                            .Select(part => (At(part.Start + 1).Symbol == ':' ? At(part.Start).Identifier : null, part.Start, part.End))
                            .ToList(),
                    });
                }
                return calls;
            }

            // 返回类型或修饰符后面跟名字和参数表，再跟 { 或 =>，就是方法声明。泛型方法和带 : base(…) 的构造函数不认。
            private List<Method> FindMethods()
            {
                var methods = new List<Method>();
                for (int name = 1; name < _tokens.Count; name++)
                {
                    if (At(name).Identifier == null || At(name + 1).Symbol != '(' || NotMethodNames.Contains(At(name).Identifier)) continue;
                    Token before = At(name - 1);
                    bool followsType = before.Identifier != null ? before.Identifier != "new" : ">]?)".IndexOf(before.Symbol) >= 0;
                    int body = ClosingBracket(name + 1) + 1;
                    bool isBlock = At(body).Symbol == '{';
                    bool isExpression = At(body).Symbol == '=' && At(body + 1).Symbol == '>';
                    if (!followsType || !isBlock && !isExpression) continue;

                    var method = new Method
                    {
                        ClassName = ClassName,
                        Name = At(name).Identifier,
                        BodyStart = body,
                        BodyEnd = isBlock ? ClosingBracket(body) : EndOfExpression(body + 2),
                    };
                    foreach ((int start, int end) in SplitByComma(name + 1, countAngleBrackets: true))
                    {
                        int parameter = start; // 参数名是等号（默认值）或逗号前面的那个词
                        while (parameter + 1 < end && At(parameter + 1).Symbol != '=') parameter++;
                        method.Parameters.Add(At(parameter).Identifier);
                        if (At(parameter - 1).Identifier == "string") method.StringParameters.Add(At(parameter).Identifier);
                    }
                    methods.Add(method);
                }
                return methods;
            }

            private IEnumerable<(int Start, int End)> SplitByComma(int open, bool countAngleBrackets)
            {
                int start = open + 1, end = ClosingBracket(open), depth = 0;
                for (int index = start; index < end; index++)
                {
                    char symbol = At(index).Symbol;
                    if (symbol == ',' && depth == 0)
                    {
                        yield return (start, index);
                        start = index + 1;
                    }
                    else if (countAngleBrackets && symbol == '<') depth++;
                    else if (countAngleBrackets && symbol == '>') depth--;
                    else depth += Nesting(index);
                }
                if (start < end) yield return (start, end);
            }

            private int ClosingBracket(int open)
            {
                int depth = 0;
                for (int index = open; index < _tokens.Count; index++)
                {
                    depth += Nesting(index);
                    if (depth == 0) return index;
                }
                return _tokens.Count;
            }

            private int EndOfExpression(int start)
            {
                int depth = 0;
                for (int index = start; index < _tokens.Count; index++)
                {
                    if (depth == 0 && (At(index).Symbol == ';' || At(index).Symbol == ',')) return index;
                    depth += Nesting(index);
                    if (depth < 0) return index;
                }
                return _tokens.Count;
            }

            private int Nesting(int index)
            {
                if ("([{".IndexOf(At(index).Symbol) >= 0) return 1;
                return ")]}".IndexOf(At(index).Symbol) >= 0 ? -1 : 0;
            }
        }

        // 把源码拆成词元，注释和预处理行丢掉。插值字符串自己的文字合成一个词元，插值洞里的代码照常拆开排在它后面。
        private sealed class Lexer
        {
            private readonly string _source;
            private readonly List<Token> _tokens = new List<Token>();
            private int _position;
            private int _line = 1;

            private Lexer(string source) => _source = source;

            internal static List<Token> Tokenize(string source)
            {
                var lexer = new Lexer(source);
                lexer.ReadCode(insideHole: false);
                return lexer._tokens;
            }

            private void ReadCode(bool insideHole)
            {
                int depth = 0;
                while (_position < _source.Length)
                {
                    char c = _source[_position];
                    string stringPrefix = StringPrefix();
                    if (stringPrefix != null) ReadString(stringPrefix);
                    else if (c == '#' || Follows("//")) MoveTo(EndOf("\n", _position));
                    else if (Follows("/*")) MoveTo(EndOf("*/", _position + 2));
                    else if (c == '\'') ReadCharacter();
                    else if (char.IsDigit(c)) MoveTo(EndOfWord(includeDots: true));
                    else if (char.IsLetter(c) || c == '_') ReadIdentifier();
                    else
                    {
                        if (insideHole && depth == 0 && (c == '}' || c == ':')) return; // 洞到头了，或者后面是格式串
                        if ("([{".IndexOf(c) >= 0) depth++;
                        if (")]}".IndexOf(c) >= 0) depth--;
                        if (!char.IsWhiteSpace(c)) _tokens.Add(new Token(_line, symbol: c));
                        MoveTo(_position + 1);
                    }
                }
            }

            // 当前位置是字符串开头时返回引号前的 $、@ 组合，否则返回 null。
            private string StringPrefix()
            {
                int quote = _position;
                while (quote < _source.Length && (_source[quote] == '$' || _source[quote] == '@')) quote++;
                return quote < _source.Length && _source[quote] == '"' ? _source.Substring(_position, quote - _position) : null;
            }

            private void ReadString(string prefix)
            {
                bool isVerbatim = prefix.IndexOf('@') >= 0;
                bool isInterpolated = prefix.IndexOf('$') >= 0;
                int line = _line, tokenIndex = _tokens.Count;
                var text = new StringBuilder();
                _tokens.Add(default); // 占住位置，保证自己的文字排在洞里的代码前面
                MoveTo(_position + prefix.Length + 1);
                while (_position < _source.Length)
                {
                    char c = _source[_position];
                    char next = _position + 1 < _source.Length ? _source[_position + 1] : '\0';
                    bool isDoubled = c == next && (isVerbatim && c == '"' || isInterpolated && (c == '{' || c == '}'));
                    if (isDoubled || !isVerbatim && c == '\\')
                    {
                        text.Append(c).Append(next);
                        MoveTo(_position + 2);
                    }
                    else if (c == '"' || !isVerbatim && c == '\n')
                    {
                        break;
                    }
                    else if (isInterpolated && c == '{')
                    {
                        MoveTo(_position + 1);
                        ReadCode(insideHole: true);
                        MoveTo(EndOf("}", _position));
                    }
                    else
                    {
                        text.Append(c);
                        MoveTo(_position + 1);
                    }
                }
                MoveTo(_position + 1);
                _tokens[tokenIndex] = new Token(line, literal: text.ToString());
            }

            private void ReadCharacter()
            {
                int end = _position + 1;
                while (_source[end] != '\'') end += _source[end] == '\\' ? 2 : 1;
                _tokens.Add(new Token(_line, literal: _source.Substring(_position + 1, end - _position - 1)));
                MoveTo(end + 1);
            }

            private void ReadIdentifier()
            {
                int end = EndOfWord(includeDots: false);
                _tokens.Add(new Token(_line, identifier: _source.Substring(_position, end - _position)));
                MoveTo(end);
            }

            private int EndOfWord(bool includeDots)
            {
                int end = _position;
                while (end < _source.Length &&
                    (char.IsLetterOrDigit(_source[end]) || _source[end] == '_' || includeDots && _source[end] == '.')) end++;
                return end;
            }

            private int EndOf(string mark, int from)
            {
                int start = _source.IndexOf(mark, from, StringComparison.Ordinal);
                return start < 0 ? _source.Length : start + mark.Length;
            }

            private bool Follows(string mark) =>
                string.CompareOrdinal(_source, _position, mark, 0, mark.Length) == 0;

            private void MoveTo(int position)
            {
                for (; _position < position && _position < _source.Length; _position++)
                    if (_source[_position] == '\n') _line++;
            }
        }
    }
}
