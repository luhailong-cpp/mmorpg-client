using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace LocalizationTools
{
    internal sealed class ExistingEntry
    {
        public uint Id { get; set; }
        public string ConstName { get; set; } = "";
        public string ZhCn { get; set; } = "";
        public string Module { get; set; } = "";
    }

    internal sealed class ExtractedEntry
    {
        public uint Id { get; set; }
        public string ConstName { get; set; } = "";
        public string Module { get; set; } = "";
        public string Bucket { get; set; } = ""; // Game | Ui | WorldAndCore
        public string ZhCn { get; set; } = "";
        public string Comment { get; set; } = "";
    }

    internal static class Program
    {
        private static readonly Regex CjkRegex = new Regex(@"[\u4e00-\u9fff]", RegexOptions.Compiled);
        private static readonly Regex SkipIdentNameRegex = new Regex(
            @"(Surname|GivenName|Sensitive|Forbidden|Banned|WordList|Charset|Regex|Pattern)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly HashSet<string> LogMethodNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "LogWarning", "LogError", "LogFormat", "LogException", "LogWarningFormat", "LogErrorFormat",
            "LogInfo", "LogDebug", "DebugLog", "Trace", "Assert", "AssertFormat", "WriteLine",
            "IsMatch", "Match", "Matches", "Replace", "Split",
        };

        // 与守卫 DiagnosticTextScanner.LogMethodName 同一条规则：Log、_log、OnLog、Trace 这类调用写的是诊断日志，
        // 只用英文，不进本地化表；抽进表会让日志语言跟着界面走。
        private static readonly Regex DiagnosticCallRegex = new Regex(
            @"^((_|_?[Oo]n)?([Ll]og|[Tt]race|[Dd]iagnose)([A-Z]\w*)?|_error)$", RegexOptions.Compiled);

        // 这个文件的 Log(...) 写的是玩家看的战报，照常抽取。
        private const string BattleReportFile = "UI/Ugui/Battle/BattlePresenter.cs";

        private static readonly string[] BannedCompliancePhrases =
        {
            "收款码", "个人收款", "微信转账", "支付宝转账", "爱发电",
            "afdian", "patreon", "ko-fi", "点广告支持作者", "看广告支持作者", "看广告打赏", "捐赠作者",
        };

        private static readonly HashSet<string> AlreadyHandMigratedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Game/Common/CurrencyLabels.cs",
            "Game/Role/RoleNameRules.cs",
            "Game/GameClient.RoleRename.cs",
            "UI/Ugui/Battle/BattleChallengePopup.cs",
        };

        public static int Main(string[] args)
        {
            string scriptsRoot = "";
            string testsRoot = "";
            string existingJson = "";
            string skipFileList = "";
            string outJson = "";
            string definesArg = "";
            bool apply = false;

            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--scripts-root": scriptsRoot = args[++i]; break;
                    case "--tests-root": testsRoot = args[++i]; break;
                    case "--existing-json": existingJson = args[++i]; break;
                    case "--skip-files": skipFileList = args[++i]; break;
                    case "--out-json": outJson = args[++i]; break;
                    case "--defines": definesArg = args[++i]; break;
                    case "--apply": apply = true; break;
                }
            }

            if (string.IsNullOrEmpty(scriptsRoot) || !Directory.Exists(scriptsRoot))
            {
                Console.Error.WriteLine("Missing --scripts-root");
                return 2;
            }

            scriptsRoot = Path.GetFullPath(scriptsRoot);
            var parseOptions = CSharpParseOptions.Default
                .WithLanguageVersion(LanguageVersion.CSharp9)
                .WithPreprocessorSymbols(
                    string.IsNullOrWhiteSpace(definesArg)
                        ? Array.Empty<string>()
                        : definesArg.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries));

            var skipRelPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(skipFileList) && File.Exists(skipFileList))
            {
                foreach (var line in File.ReadAllLines(skipFileList))
                {
                    var norm = NormalizeRelPath(line.Trim());
                    if (!string.IsNullOrEmpty(norm)) skipRelPaths.Add(norm);
                }
            }

            // Pre-load existing zh_cn -> (id, constName) from UiText.xlsx + ServerText.xlsx
            var existingByText = new Dictionary<string, (uint Id, string ConstName)>(StringComparer.Ordinal);
            var usedConstNames = new HashSet<string>(StringComparer.Ordinal);
            var usedIds = new HashSet<uint>();
            if (!string.IsNullOrEmpty(existingJson) && File.Exists(existingJson))
            {
                var list = JsonSerializer.Deserialize<List<ExistingEntry>>(File.ReadAllText(existingJson, Encoding.UTF8))
                    ?? new List<ExistingEntry>();
                foreach (var item in list)
                {
                    usedIds.Add(item.Id);
                    usedConstNames.Add(item.ConstName);
                    if (!string.IsNullOrEmpty(item.ZhCn) && !existingByText.ContainsKey(item.ZhCn))
                    {
                        existingByText[item.ZhCn] = (item.Id, item.ConstName);
                    }
                }
            }

            var allScriptFiles = Directory.GetFiles(scriptsRoot, "*.cs", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Pass 1: Collect all identifiers referenced in compile-time-constant contexts (across Scripts + Tests)
            var constOnlyIdents = new HashSet<string>(StringComparer.Ordinal);
            var scanFiles = new List<string>(allScriptFiles);
            if (!string.IsNullOrEmpty(testsRoot) && Directory.Exists(testsRoot))
            {
                scanFiles.AddRange(Directory.GetFiles(testsRoot, "*.cs", SearchOption.AllDirectories));
            }
            foreach (var file in scanFiles)
            {
                var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file, Encoding.UTF8), parseOptions);
                var collector = new ConstContextIdentifierCollector(constOnlyIdents);
                collector.Visit(tree.GetRoot());
            }

            // Track next IDs per bucket (strictly disjoint ID ranges)
            var nextIdByBucket = new Dictionary<string, uint>(StringComparer.Ordinal)
            {
                ["Game"] = 300001u,
                ["Ui"] = 400001u,
                ["WorldAndCore"] = 500001u,
            };
            var seqByPrefix = new Dictionary<string, int>(StringComparer.Ordinal);
            var extractedEntries = new List<ExtractedEntry>();

            int filesScanned = 0;
            int filesModified = 0;
            int filesSkippedDirty = 0;
            int totalPlainRewritten = 0;
            int totalInterpRewritten = 0;
            int totalConstConverted = 0;
            int totalReusedExisting = 0;
            int totalSkippedBadBraces = 0;
            int totalSkippedPath = 0;
            int totalSkippedBanned = 0;

            foreach (var file in allScriptFiles)
            {
                string rel = NormalizeRelPath(Path.GetRelativePath(scriptsRoot, file));
                if (rel.StartsWith("ThirdParty/", StringComparison.OrdinalIgnoreCase) ||
                    rel.StartsWith("Localization/", StringComparison.OrdinalIgnoreCase) ||
                    rel.StartsWith("App/", StringComparison.OrdinalIgnoreCase) ||
                    ("/" + rel).IndexOf("/Generated/", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }
                if (AlreadyHandMigratedFiles.Contains(rel))
                {
                    continue;
                }
                if (skipRelPaths.Contains(rel) || skipRelPaths.Contains("Assets/Scripts/" + rel))
                {
                    filesSkippedDirty++;
                    continue;
                }

                filesScanned++;
                string source = File.ReadAllText(file, Encoding.UTF8);
                if (!CjkRegex.IsMatch(source))
                {
                    continue;
                }

                var tree = CSharpSyntaxTree.ParseText(source, parseOptions, path: file);
                var root = (CompilationUnitSyntax)tree.GetRoot();
                bool hasLocalUiTextCollision = HasUiTextCollision(root);
                (string bucket, string moduleName, string constPrefix) = ClassifyFile(rel);

                var rewriter = new LocalizationRewriter(
                    relPath: rel,
                    bucket: bucket,
                    moduleName: moduleName,
                    constPrefix: constPrefix,
                    useGlobalQualified: hasLocalUiTextCollision,
                    constOnlyIdents: constOnlyIdents,
                    existingByText: existingByText,
                    usedConstNames: usedConstNames,
                    usedIds: usedIds,
                    nextIdByBucket: nextIdByBucket,
                    seqByPrefix: seqByPrefix,
                    extractedEntries: extractedEntries);

                var newRoot = (CompilationUnitSyntax)rewriter.Visit(root);
                totalPlainRewritten += rewriter.PlainRewritten;
                totalInterpRewritten += rewriter.InterpRewritten;
                totalConstConverted += rewriter.ConstConverted;
                totalReusedExisting += rewriter.ReusedExisting;
                totalSkippedBadBraces += rewriter.SkippedBadBraces;
                totalSkippedPath += rewriter.SkippedPath;
                totalSkippedBanned += rewriter.SkippedBanned;

                if (rewriter.PlainRewritten == 0 && rewriter.InterpRewritten == 0)
                {
                    continue;
                }

                if (!hasLocalUiTextCollision && !HasLocalizationUsing(newRoot))
                {
                    var usingDirective = SyntaxFactory.UsingDirective(
                            SyntaxFactory.ParseName("MmorpgClient.Localization"))
                        .WithUsingKeyword(
                            SyntaxFactory.Token(SyntaxKind.UsingKeyword)
                                .WithTrailingTrivia(SyntaxFactory.Space))
                        .WithTrailingTrivia(source.Contains("\r\n") ? SyntaxFactory.CarriageReturnLineFeed : SyntaxFactory.LineFeed);
                    // Put with existing usings if any; preserve leading trivia of first node if inserting at top
                    if (newRoot.Usings.Count > 0)
                    {
                        newRoot = newRoot.AddUsings(usingDirective);
                    }
                    else
                    {
                        var firstToken = newRoot.GetFirstToken();
                        var leading = firstToken.LeadingTrivia;
                        newRoot = newRoot.ReplaceToken(firstToken, firstToken.WithLeadingTrivia(SyntaxTriviaList.Empty));
                        usingDirective = usingDirective.WithLeadingTrivia(leading);
                        newRoot = newRoot.AddUsings(usingDirective);
                    }
                }

                filesModified++;
                if (apply)
                {
                    // Preserve original UTF-8 BOM presence if any
                    bool hasBom = FileHasUtf8Bom(file);
                    File.WriteAllText(file, newRoot.ToFullString(), new UTF8Encoding(hasBom));
                }
            }

            if (!string.IsNullOrEmpty(outJson))
            {
                var outDir = Path.GetDirectoryName(Path.GetFullPath(outJson));
                if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
                var jsonOpts = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                };
                File.WriteAllText(outJson, JsonSerializer.Serialize(extractedEntries, jsonOpts), new UTF8Encoding(false));
            }

            Console.WriteLine($"Mode: {(apply ? "APPLY" : "DRY-RUN")}");
            Console.WriteLine($"Files scanned: {filesScanned}, modified: {filesModified}, skipped_dirty_wip: {filesSkippedDirty}");
            Console.WriteLine($"Literals rewritten: plain={totalPlainRewritten}, interp={totalInterpRewritten}, const_converted={totalConstConverted}");
            Console.WriteLine($"Reused existing IDs: {totalReusedExisting}, new unique extracted entries: {extractedEntries.Count}");
            Console.WriteLine($"  Bucket Game:         {extractedEntries.Count(e => e.Bucket == "Game")}");
            Console.WriteLine($"  Bucket Ui:           {extractedEntries.Count(e => e.Bucket == "Ui")}");
            Console.WriteLine($"  Bucket WorldAndCore: {extractedEntries.Count(e => e.Bucket == "WorldAndCore")}");
            Console.WriteLine($"Skipped safely: bad_braces={totalSkippedBadBraces}, path={totalSkippedPath}, banned={totalSkippedBanned}");
            return 0;
        }

        private static bool FileHasUtf8Bom(string path)
        {
            using var fs = File.OpenRead(path);
            if (fs.Length < 3) return false;
            return fs.ReadByte() == 0xEF && fs.ReadByte() == 0xBB && fs.ReadByte() == 0xBF;
        }

        private static string NormalizeRelPath(string p) => p.Replace('\\', '/').TrimStart('/');

        private static (string Bucket, string Module, string Prefix) ClassifyFile(string rel)
        {
            string[] segs = rel.Split('/');
            string top = segs[0];
            string sub = segs.Length >= 3 && string.Equals(segs[1], "Ugui", StringComparison.OrdinalIgnoreCase)
                ? segs[2]
                : (segs.Length >= 2 ? segs[1] : top);
            string subClean = Regex.Replace(Path.GetFileNameWithoutExtension(sub), @"[^A-Za-z0-9]", "");
            if (string.IsNullOrEmpty(subClean)) subClean = "Misc";

            if (string.Equals(top, "Game", StringComparison.OrdinalIgnoreCase))
            {
                return ("Game", "Game_" + subClean, "GAME_" + subClean.ToUpperInvariant());
            }
            if (string.Equals(top, "UI", StringComparison.OrdinalIgnoreCase))
            {
                return ("Ui", "Ui_" + subClean, "UI_" + subClean.ToUpperInvariant());
            }
            string topClean = Regex.Replace(top, @"[^A-Za-z0-9]", "").ToUpperInvariant();
            return ("WorldAndCore", top + "_" + subClean, topClean + "_" + subClean.ToUpperInvariant());
        }

        private static bool HasLocalizationUsing(CompilationUnitSyntax root)
        {
            foreach (var u in root.Usings)
            {
                if (string.Equals(u.Name?.ToString(), "MmorpgClient.Localization", StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static bool HasUiTextCollision(CompilationUnitSyntax root)
        {
            foreach (var token in root.DescendantTokens())
            {
                if (token.IsKind(SyntaxKind.IdentifierToken) &&
                    (token.ValueText == "UiText" || token.ValueText == "UiTextIds"))
                {
                    // Check if it's a declaration (not already a call to MmorpgClient.Localization.UiText)
                    if (token.Parent is TypeDeclarationSyntax ||
                        token.Parent is VariableDeclaratorSyntax ||
                        token.Parent is PropertyDeclarationSyntax ||
                        token.Parent is MethodDeclarationSyntax ||
                        token.Parent is ParameterSyntax)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        internal static bool ContainsCjk(string s) => !string.IsNullOrEmpty(s) && CjkRegex.IsMatch(s);

        internal static bool ContainsBannedCompliancePhrase(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            string low = s.ToLowerInvariant();
            for (int i = 0; i < BannedCompliancePhrases.Length; i++)
            {
                if (low.IndexOf(BannedCompliancePhrases[i], StringComparison.Ordinal) >= 0)
                    return true;
            }
            return false;
        }

        internal static bool LooksLikeAssetOrPath(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            return s.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                || s.StartsWith("UI/", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith(".pb", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsValidCSharpFormatString(string text)
        {
            int n = text.Length;
            int i = 0;
            while (i < n)
            {
                char ch = text[i];
                if (ch == '{')
                {
                    if (i + 1 < n && text[i + 1] == '{') { i += 2; continue; }
                    int close = text.IndexOf('}', i + 1);
                    if (close == -1) return false;
                    string body = text.Substring(i + 1, close - i - 1);
                    if (body.Length == 0 || body.IndexOf('{') >= 0) return false;
                    int sep = body.IndexOfAny(new[] { ':', ',' });
                    string head = sep >= 0 ? body.Substring(0, sep) : body;
                    if (head.Length == 0 || !head.All(char.IsDigit)) return false;
                    i = close + 1;
                }
                else if (ch == '}')
                {
                    if (i + 1 < n && text[i + 1] == '}') { i += 2; continue; }
                    return false;
                }
                else
                {
                    i++;
                }
            }
            return true;
        }

        private sealed class ConstContextIdentifierCollector : CSharpSyntaxWalker
        {
            private readonly HashSet<string> _target;
            private int _constDepth;

            public ConstContextIdentifierCollector(HashSet<string> target)
            {
                _target = target;
            }

            private void CollectSubtree(SyntaxNode node)
            {
                if (node == null) return;
                _constDepth++;
                base.Visit(node);
                _constDepth--;
            }

            public override void VisitAttribute(AttributeSyntax node) => CollectSubtree(node.ArgumentList);
            public override void VisitCaseSwitchLabel(CaseSwitchLabelSyntax node) => CollectSubtree(node.Value);
            public override void VisitConstantPattern(ConstantPatternSyntax node) => CollectSubtree(node.Expression);
            public override void VisitParameter(ParameterSyntax node)
            {
                if (node.Default != null) CollectSubtree(node.Default.Value);
            }
            public override void VisitFieldDeclaration(FieldDeclarationSyntax node)
            {
                if (node.Modifiers.Any(m => m.IsKind(SyntaxKind.ConstKeyword)))
                {
                    foreach (var v in node.Declaration.Variables)
                    {
                        if (v.Initializer != null) CollectSubtree(v.Initializer.Value);
                    }
                    return;
                }
                base.VisitFieldDeclaration(node);
            }
            public override void VisitLocalDeclarationStatement(LocalDeclarationStatementSyntax node)
            {
                if (node.Modifiers.Any(m => m.IsKind(SyntaxKind.ConstKeyword)))
                {
                    foreach (var v in node.Declaration.Variables)
                    {
                        if (v.Initializer != null) CollectSubtree(v.Initializer.Value);
                    }
                    return;
                }
                base.VisitLocalDeclarationStatement(node);
            }
            public override void VisitIdentifierName(IdentifierNameSyntax node)
            {
                if (_constDepth > 0)
                {
                    _target.Add(node.Identifier.ValueText);
                }
                base.VisitIdentifierName(node);
            }
        }

        private sealed class LocalizationRewriter : CSharpSyntaxRewriter
        {
            private readonly string _relPath;
            private readonly string _bucket;
            private readonly string _moduleName;
            private readonly string _constPrefix;
            private readonly string _uiTextExpr;
            private readonly string _uiTextIdsExpr;
            private readonly HashSet<string> _constOnlyIdents;
            private readonly Dictionary<string, (uint Id, string ConstName)> _existingByText;
            private readonly HashSet<string> _usedConstNames;
            private readonly HashSet<uint> _usedIds;
            private readonly Dictionary<string, uint> _nextIdByBucket;
            private readonly Dictionary<string, int> _seqByPrefix;
            private readonly List<ExtractedEntry> _extractedEntries;

            public int PlainRewritten { get; private set; }
            public int InterpRewritten { get; private set; }
            public int ConstConverted { get; private set; }
            public int ReusedExisting { get; private set; }
            public int SkippedBadBraces { get; private set; }
            public int SkippedPath { get; private set; }
            public int SkippedBanned { get; private set; }

            public LocalizationRewriter(
                string relPath,
                string bucket,
                string moduleName,
                string constPrefix,
                bool useGlobalQualified,
                HashSet<string> constOnlyIdents,
                Dictionary<string, (uint Id, string ConstName)> existingByText,
                HashSet<string> usedConstNames,
                HashSet<uint> usedIds,
                Dictionary<string, uint> nextIdByBucket,
                Dictionary<string, int> seqByPrefix,
                List<ExtractedEntry> extractedEntries)
            {
                _relPath = relPath;
                _bucket = bucket;
                _moduleName = moduleName;
                _constPrefix = constPrefix;
                _uiTextExpr = useGlobalQualified ? "global::MmorpgClient.Localization.UiText" : "UiText";
                _uiTextIdsExpr = useGlobalQualified ? "global::MmorpgClient.Localization.UiTextIds" : "UiTextIds";
                _constOnlyIdents = constOnlyIdents;
                _existingByText = existingByText;
                _usedConstNames = usedConstNames;
                _usedIds = usedIds;
                _nextIdByBucket = nextIdByBucket;
                _seqByPrefix = seqByPrefix;
                _extractedEntries = extractedEntries;
            }

            // Never rewrite inside attributes, switch case labels, patterns, or default param values.
            public override SyntaxNode VisitAttribute(AttributeSyntax node) => node;
            public override SyntaxNode VisitCaseSwitchLabel(CaseSwitchLabelSyntax node) => node;
            public override SyntaxNode VisitConstantPattern(ConstantPatternSyntax node) => node;
            public override SyntaxNode VisitRelationalPattern(RelationalPatternSyntax node) => node;

            public override SyntaxNode VisitParameter(ParameterSyntax node)
            {
                // Preserve compile-time constant default parameter values untouched.
                return node;
            }

            public override SyntaxNode VisitObjectCreationExpression(ObjectCreationExpressionSyntax node)
            {
                string typeName = node.Type.ToString();
                if (typeName.EndsWith("Exception", StringComparison.Ordinal) ||
                    typeName.EndsWith("Issue", StringComparison.Ordinal) ||
                    typeName == "Regex" ||
                    typeName.EndsWith(".Regex", StringComparison.Ordinal))
                {
                    return node;
                }
                return base.VisitObjectCreationExpression(node);
            }

            private static string NameOf(ExpressionSyntax expression) => expression switch
            {
                IdentifierNameSyntax id => id.Identifier.ValueText,
                MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
                MemberBindingExpressionSyntax mb => mb.Name.Identifier.ValueText,
                _ => "",
            };

            // 委托的 X.Invoke(...) 和 X?.Invoke(...) 就是调用 X。
            private static string CalleeName(InvocationExpressionSyntax node)
            {
                string name = NameOf(node.Expression);
                if (name != "Invoke") return name;
                return NameOf(node.Expression is MemberAccessExpressionSyntax ma
                    ? ma.Expression
                    : (node.Parent as ConditionalAccessExpressionSyntax)?.Expression);
            }

            public override SyntaxNode VisitInvocationExpression(InvocationExpressionSyntax node)
            {
                string methodName = CalleeName(node);
                bool isBattleReport = methodName == "Log" && _relPath == BattleReportFile;
                if (LogMethodNames.Contains(methodName) || DiagnosticCallRegex.IsMatch(methodName) && !isBattleReport)
                {
                    return node;
                }
                // Also skip Debug.Log* / Logger.* calls
                if (node.Expression is MemberAccessExpressionSyntax ma2 &&
                    (ma2.Expression.ToString().EndsWith("Debug", StringComparison.Ordinal) ||
                     ma2.Expression.ToString().EndsWith("Logger", StringComparison.Ordinal) ||
                     ma2.Expression.ToString().EndsWith("Assert", StringComparison.Ordinal) ||
                     ma2.Expression.ToString().EndsWith("Regex", StringComparison.Ordinal)))
                {
                    return node;
                }
                return base.VisitInvocationExpression(node);
            }

            public override SyntaxNode VisitVariableDeclarator(VariableDeclaratorSyntax node)
            {
                if (SkipIdentNameRegex.IsMatch(node.Identifier.ValueText))
                {
                    return node;
                }
                return base.VisitVariableDeclarator(node);
            }

            public override SyntaxNode VisitPropertyDeclaration(PropertyDeclarationSyntax node)
            {
                if (SkipIdentNameRegex.IsMatch(node.Identifier.ValueText))
                {
                    return node;
                }
                return base.VisitPropertyDeclaration(node);
            }

            public override SyntaxNode VisitFieldDeclaration(FieldDeclarationSyntax node)
            {
                if (!node.Modifiers.Any(m => m.IsKind(SyntaxKind.ConstKeyword)))
                {
                    return base.VisitFieldDeclaration(node);
                }

                // Only convert single-variable `const string X = "中文";` that is NOT referenced in any constant-only context
                if (node.Declaration.Variables.Count != 1)
                    return node;
                string typeStr = node.Declaration.Type.ToString();
                if (typeStr != "string" && typeStr != "String" && typeStr != "System.String")
                    return node;

                var variable = node.Declaration.Variables[0];
                string varName = variable.Identifier.ValueText;
                if (SkipIdentNameRegex.IsMatch(varName) || _constOnlyIdents.Contains(varName))
                    return node;
                if (!TryEvaluatePureStringConcat(variable.Initializer?.Value, out string val))
                    return node;

                if (!CanExtractPlain(val))
                    return node;

                string constName = RegisterText(val);
                var modifiers = new SyntaxTokenList(
                    node.Modifiers
                        .Where(m => !m.IsKind(SyntaxKind.ConstKeyword))
                        .Select(m => m.WithTriviaFrom(m)));
                // Ensure static modifier is present (const is implicitly static in C#)
                if (!modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword)))
                {
                    modifiers = modifiers.Add(SyntaxFactory.Token(SyntaxKind.StaticKeyword).WithTrailingTrivia(SyntaxFactory.Space));
                }

                string modText = string.Join(" ", modifiers.Select(m => m.Text));
                string propCode = $"{modText} string {varName} => {_uiTextExpr}.Get({_uiTextIdsExpr}.{constName});";
                var propDecl = (PropertyDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration(propCode);
                propDecl = propDecl
                    .WithLeadingTrivia(node.GetLeadingTrivia())
                    .WithTrailingTrivia(node.GetTrailingTrivia());

                PlainRewritten++;
                ConstConverted++;
                return propDecl;
            }

            public override SyntaxNode VisitLocalDeclarationStatement(LocalDeclarationStatementSyntax node)
            {
                if (!node.Modifiers.Any(m => m.IsKind(SyntaxKind.ConstKeyword)))
                {
                    return base.VisitLocalDeclarationStatement(node);
                }

                if (node.Declaration.Variables.Count != 1)
                    return node;
                string typeStr = node.Declaration.Type.ToString();
                if (typeStr != "string" && typeStr != "String" && typeStr != "System.String")
                    return node;

                var variable = node.Declaration.Variables[0];
                string varName = variable.Identifier.ValueText;
                if (SkipIdentNameRegex.IsMatch(varName) || _constOnlyIdents.Contains(varName))
                    return node;
                if (!TryEvaluatePureStringConcat(variable.Initializer?.Value, out string val))
                    return node;

                if (!CanExtractPlain(val))
                    return node;

                string constName = RegisterText(val);
                string stmtCode = $"string {varName} = {_uiTextExpr}.Get({_uiTextIdsExpr}.{constName});";
                var newStmt = (LocalDeclarationStatementSyntax)SyntaxFactory.ParseStatement(stmtCode);
                newStmt = newStmt
                    .WithLeadingTrivia(node.GetLeadingTrivia())
                    .WithTrailingTrivia(node.GetTrailingTrivia());

                PlainRewritten++;
                ConstConverted++;
                return newStmt;
            }

            public override SyntaxNode VisitLiteralExpression(LiteralExpressionSyntax node)
            {
                if (!node.IsKind(SyntaxKind.StringLiteralExpression))
                    return node;

                string val = node.Token.ValueText;
                if (!CanExtractPlain(val))
                    return node;

                string constName = RegisterText(val);
                PlainRewritten++;
                return SyntaxFactory.ParseExpression($"{_uiTextExpr}.Get({_uiTextIdsExpr}.{constName})")
                    .WithLeadingTrivia(node.GetLeadingTrivia())
                    .WithTrailingTrivia(node.GetTrailingTrivia());
            }

            public override SyntaxNode VisitInterpolatedStringExpression(InterpolatedStringExpressionSyntax node)
            {
                bool anyTextHasCjk = false;
                foreach (var content in node.Contents)
                {
                    if (content is InterpolatedStringTextSyntax txt && ContainsCjk(txt.TextToken.ValueText))
                    {
                        anyTextHasCjk = true;
                        break;
                    }
                }
                if (!anyTextHasCjk)
                {
                    // Still visit embedded expressions (e.g. $"{(ok ? "成功" : "失败")}")
                    return base.VisitInterpolatedStringExpression(node);
                }

                var sb = new StringBuilder();
                var argExprs = new List<ExpressionSyntax>();
                int argIdx = 0;

                foreach (var content in node.Contents)
                {
                    if (content is InterpolatedStringTextSyntax txt)
                    {
                        string raw = txt.TextToken.ValueText;
                        for (int i = 0; i < raw.Length; i++)
                        {
                            char c = raw[i];
                            if (c == '{') sb.Append("{{");
                            else if (c == '}') sb.Append("}}");
                            else sb.Append(c);
                        }
                    }
                    else if (content is InterpolationSyntax interp)
                    {
                        var visitedExpr = (ExpressionSyntax)Visit(interp.Expression);
                        string alignPart = interp.AlignmentClause != null ? interp.AlignmentClause.ToString() : "";
                        string fmtPart = interp.FormatClause != null ? interp.FormatClause.ToString() : "";
                        if (fmtPart.IndexOf('{') >= 0 || fmtPart.IndexOf('}') >= 0 ||
                            alignPart.IndexOf('{') >= 0 || alignPart.IndexOf('}') >= 0)
                        {
                            SkippedBadBraces++;
                            return base.VisitInterpolatedStringExpression(node);
                        }
                        sb.Append('{').Append(argIdx).Append(alignPart).Append(fmtPart).Append('}');

                        // Disambiguate null/default literal against params object[]
                        if (visitedExpr is LiteralExpressionSyntax l &&
                            (l.IsKind(SyntaxKind.NullLiteralExpression) || l.IsKind(SyntaxKind.DefaultLiteralExpression)))
                        {
                            visitedExpr = SyntaxFactory.ParseExpression("(object)" + visitedExpr.ToFullString().Trim());
                        }
                        argExprs.Add(visitedExpr.WithoutTrivia());
                        argIdx++;
                    }
                }

                string template = sb.ToString();
                if (ContainsBannedCompliancePhrase(template))
                {
                    SkippedBanned++;
                    return node;
                }
                if (!IsValidCSharpFormatString(template))
                {
                    SkippedBadBraces++;
                    return base.VisitInterpolatedStringExpression(node);
                }

                string constName = RegisterText(template);
                InterpRewritten++;

                ExpressionSyntax call;
                if (argExprs.Count == 0)
                {
                    call = SyntaxFactory.ParseExpression($"{_uiTextExpr}.Get({_uiTextIdsExpr}.{constName})");
                }
                else
                {
                    var argList = new List<ArgumentSyntax>(argExprs.Count + 1)
                    {
                        SyntaxFactory.Argument(SyntaxFactory.ParseExpression($"{_uiTextIdsExpr}.{constName}")),
                    };
                    foreach (var expr in argExprs)
                    {
                        argList.Add(SyntaxFactory.Argument(expr));
                    }
                    call = SyntaxFactory.InvocationExpression(
                        SyntaxFactory.ParseExpression($"{_uiTextExpr}.Format"),
                        SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(argList)));
                }

                return call
                    .WithLeadingTrivia(node.GetLeadingTrivia())
                    .WithTrailingTrivia(node.GetTrailingTrivia());
            }

            private static bool TryEvaluatePureStringConcat(ExpressionSyntax expr, out string value)
            {
                if (expr is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.StringLiteralExpression))
                {
                    value = lit.Token.ValueText;
                    return true;
                }
                if (expr is BinaryExpressionSyntax bin && bin.IsKind(SyntaxKind.AddExpression))
                {
                    if (TryEvaluatePureStringConcat(bin.Left, out string left) &&
                        TryEvaluatePureStringConcat(bin.Right, out string right))
                    {
                        value = left + right;
                        return true;
                    }
                }
                if (expr is ParenthesizedExpressionSyntax paren)
                {
                    return TryEvaluatePureStringConcat(paren.Expression, out value);
                }
                value = null;
                return false;
            }

            private bool CanExtractPlain(string val)
            {
                if (!ContainsCjk(val)) return false;
                if (ContainsBannedCompliancePhrase(val))
                {
                    SkippedBanned++;
                    return false;
                }
                if (LooksLikeAssetOrPath(val))
                {
                    SkippedPath++;
                    return false;
                }
                if (!IsValidCSharpFormatString(val))
                {
                    SkippedBadBraces++;
                    return false;
                }
                return true;
            }

            private string RegisterText(string text)
            {
                if (_existingByText.TryGetValue(text, out var existing))
                {
                    ReusedExisting++;
                    return existing.ConstName;
                }

                uint nextId = _nextIdByBucket[_bucket];
                while (_usedIds.Contains(nextId)) nextId++;
                _nextIdByBucket[_bucket] = nextId + 1;
                _usedIds.Add(nextId);

                int seq = _seqByPrefix.TryGetValue(_constPrefix, out int cur) ? cur + 1 : 1;
                string constName;
                do
                {
                    constName = $"{_constPrefix}_{seq:D4}";
                    seq++;
                } while (!_usedConstNames.Add(constName));
                _seqByPrefix[_constPrefix] = seq - 1;

                _existingByText[text] = (nextId, constName);
                _extractedEntries.Add(new ExtractedEntry
                {
                    Id = nextId,
                    ConstName = constName,
                    Module = _moduleName,
                    Bucket = _bucket,
                    ZhCn = text,
                    Comment = _relPath,
                });
                return constName;
            }
        }
    }
}
