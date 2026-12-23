using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Localization
{
    /// <summary>
    /// 客户端的诊断日志、异常文案和校验问题描述一律英文，也不从本地化表取字：取了就跟着界面语言变，出事时搜不到。
    /// 红了怎么改、什么情况才登记例外，见 Docs/rules/naming-and-boundaries.md「中文协作与英文日志约定」。
    /// </summary>
    public sealed class DiagnosticTextEnglishTests
    {
        // 名字像日志、内容其实写给玩家看的调用，以及理由。源码里已经没有对应的文本时测试会红，把登记一起删掉。
        private static readonly Dictionary<(string Path, string Callee), string> PlayerFacingCalls =
            new Dictionary<(string Path, string Callee), string>
            {
                [("UI/Ugui/Battle/BattlePresenter.cs", "Log")] = "battle report shown on the battle screen",
                [("UI/Ugui/Battle/BattlePresenter.cs", "PlayCast")] = "skill and item lines of the same battle report",
            };

        [Test]
        public void ClientDiagnosticsAreEnglishAndIndependentOfTheUiLanguage()
        {
            List<DiagnosticTextScanner.Finding> findings = DiagnosticTextScanner.Scan(ClientSources());

            string[] violations = findings
                .Where(finding => !PlayerFacingCalls.ContainsKey((finding.Path, finding.Callee)))
                .Select(finding => finding.ToString()).ToArray();
            if (violations.Length > 0)
                Assert.Fail("Chinese or localized text reaches a log, an exception or a validation issue:\n" + string.Join("\n", violations));

            string[] stale = PlayerFacingCalls
                .Where(entry => !findings.Any(finding => (finding.Path, finding.Callee) == entry.Key))
                .Select(entry => $"{entry.Key.Path} {entry.Key.Callee} ({entry.Value})").ToArray();
            if (stale.Length > 0)
                Assert.Fail("These registrations no longer match any source text, remove them:\n" + string.Join("\n", stale));
        }

        // 片段里用反引号代替双引号，免得满屏转义。第一个参数是应当报出的处数。
        [TestCase(1, "Debug.LogWarning(`[X] 失败：` + e.Message);", TestName = "Scanner_LiteralInLog")]
        [TestCase(1, "throw new System.InvalidOperationException($`地图 {id} 无效`);", TestName = "Scanner_InterpolatedException")]
        [TestCase(1, "issues.Add(new TopologyValidationIssue(`V1`, 0u, `传送门图为空`));", TestName = "Scanner_ValidationIssue")]
        [TestCase(1, "_log?.Invoke(UiText.Get(UiTextIds.A));", TestName = "Scanner_UiTextInLogDelegate")]
        [TestCase(1, "void Use() { string text = UiText.Format(UiTextIds.A, 1); Status(text); Log($`[flow] {text}`); }",
            TestName = "Scanner_UiTextThroughLocalVariable")]
        [TestCase(1, "void Fail(string stage, string reason) { Debug.LogError($`stage={stage} reason={reason}`); } " +
            "void Use() { Fail(`login`, UiText.Get(UiTextIds.A)); }", TestName = "Scanner_UiTextThroughParameter")]
        [TestCase(1, "void Warn(string line) => Debug.LogWarning(line); void Fail(string reason) { Warn(`x ` + reason); } " +
            "void Use() { Fail(`超时`); }", TestName = "Scanner_LiteralThroughTwoMethods")]
        [TestCase(1, "#region it's 中文\n/* Debug.Log(`中文`) */ var a = @`c:\\`; var b = '`'; " +
            "var c = $`{{{(x ? `中` : `文`)}:{n:0.0}}}`; Debug.Log(`中文`); // Debug.Log(`中文`)", TestName = "Scanner_SkipsCommentsAndReadsEveryStringForm")]
        [TestCase(0, "Debug.Log($`[X] ready count={n:0} lang={UiText.CurrentLanguage}`); // 中文注释", TestName = "Scanner_AcceptsEnglishLog")]
        [TestCase(0, "label.text = UiText.Get(UiTextIds.A); Show(`中文`);", TestName = "Scanner_AcceptsPlayerText")]
        [TestCase(0, "void Report(Action<string> onError, string playerText, string diagnostic) { Log(`failed: ` + diagnostic); onError(playerText); } " +
            "void Use() { Report(cb, UiText.Get(UiTextIds.A), `timeout`); }", TestName = "Scanner_AcceptsPlayerTextNextToDiagnostic")]
        [TestCase(0, "void Use(string label) { Debug.Log(label == UiText.Get(UiTextIds.A) ? `accept` : `reject`); }",
            TestName = "Scanner_AcceptsComparison")]
        [TestCase(0, "void Skin(string key) { if (key == null) throw new ArgumentNullException(nameof(key)); } " +
            "void Use() { Skin(UiText.Get(UiTextIds.A)); }", TestName = "Scanner_AcceptsNameof")]
        public void ScannerReportsOnlyTextThatReachesDiagnostics(int expected, string snippet)
        {
            AssertFindings(expected, ("Sample.cs", snippet));
        }

        [Test]
        public void ScannerFollowsAMethodDeclaredInAnotherClass()
        {
            AssertFindings(1,
                ("Game/GameClient.cs", "internal void ReportFailure(Action<string> onError, string playerText, string diagnostic) { Log(diagnostic); }"),
                ("Game/Travel/ZoneTravel.cs", "void Use() { _game.ReportFailure(cb, UiText.Get(UiTextIds.A), UiText.Get(UiTextIds.B)); }"));
        }

        private static void AssertFindings(int expected, params (string Path, string Source)[] sources)
        {
            List<DiagnosticTextScanner.Finding> findings =
                DiagnosticTextScanner.Scan(sources.Select(source => (source.Path, source.Source.Replace('`', '"'))));
            Assert.That(findings.Count, Is.EqualTo(expected), string.Join("\n", findings));
        }

        internal static IEnumerable<(string Path, string Source)> ClientSources()
        {
            string root = Path.Combine(Directory.GetCurrentDirectory(), "Assets", "Scripts");
            foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string path = file.Substring(root.Length + 1).Replace('\\', '/');
                if (path.Contains("/Generated/") || path.StartsWith("ThirdParty/", StringComparison.Ordinal)) continue;
                yield return (path, File.ReadAllText(file));
            }
        }
    }
}
