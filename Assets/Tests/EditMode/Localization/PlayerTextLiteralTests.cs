using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace MmorpgClient.Tests.EditMode.Localization
{
    /// <summary>
    /// 玩家看得见的文字一律从 UiText 表取，源码里不写中文字面量：写了，英文界面就显示中文。
    /// 红了怎么改、什么情况才登记豁免，见 Docs/design/localization-ui-text-system.md §1.1「守卫」。
    /// </summary>
    public sealed class PlayerTextLiteralTests
    {
        // 整个文件不进玩家界面：开发工具、演示与沙盒场景，以及按中文规则生成的随机名字库。
        private static readonly Dictionary<string, string> ExemptFiles = new Dictionary<string, string>
        {
            ["App/CombatFxVerification.cs"] = "dev-only effect verification scene",
            ["App/DevRoleCreatePerfProbe.cs"] = "dev-only performance probe",
            ["App/DevTeamInvitationDriver.cs"] = "dev-only test driver",
            ["App/FrostFxVerification.cs"] = "dev-only effect verification scene",
            ["App/LocalGmCurrencyClient.cs"] = "local GM tool",
            ["App/LocalGmCurrencyDebugUi.cs"] = "local GM tool",
            ["App/PresentationShowcase.cs"] = "presentation showcase scene",
            ["Game/Role/RoleNameRules.cs"] = "dictionary for random character names",
            ["World/CurrentMaps/YunyinComparisonPreview.cs"] = "map comparison preview scene",
            ["World/Qdao2DMountShowcaseDriver.cs"] = "mount showcase scene",
            ["World/Qdao2DSkeletalRigCatalog.cs"] = "rig names for the sandbox; players see QdaoCharacterCatalog.ResolvePlayerFacingName",
            ["World/Tianyong/TianyongSandboxBootstrap.cs"] = "sandbox scene",
            ["World/ZhaoYun3DCompareDriver.cs"] = "dev-only 3D vs 2D experimental comparison showcase and sandbox scene",
        };

        // 正式代码里不当文字显示的单个字面量。
        private static readonly Dictionary<(string Path, string Literal), string> ExemptLiterals =
            new Dictionary<(string Path, string Literal), string>
            {
                [("UI/Ugui/Battle/BattleArtCatalog.cs", "野怪")] = "keyword compared with table data",
                [("UI/Ugui/Battle/BattleArtCatalog.cs", "0123456789-+闪暴击")] = "cell order of the damage digit sprite sheet",
                [("UI/Ugui/Skills/SkillBookModels.cs", "障碍")] = "skill category compared with table data",
                [("UI/Ugui/Skills/SkillBookModels.cs", "辅助")] = "skill category compared with table data",
                [("UI/Ugui/Skills/SkillBookModels.cs", "治疗")] = "skill category compared with table data",
                [("UI/Ugui/Social/SocialWindow.FidelityPages.cs", "，")] = "punctuation that splits rumor text in either language",
                [("UI/Ugui/Social/SocialWindow.FidelityPages.cs", "。")] = "punctuation that splits rumor text in either language",
                [("UI/Ugui/Social/SocialWindow.FidelityPages.cs", "！")] = "punctuation that splits rumor text in either language",
                [("UI/Ugui/Social/SocialWindow.FidelityPages.cs", "「")] = "quote that marks a name in Chinese rumor text",
                [("UI/Ugui/Social/SocialWindow.FidelityPages.cs", "」")] = "quote that marks a name in Chinese rumor text",
                [("UI/Ugui/Jianghu/JianghuDuelWindow.cs", "，")] = "separator accepted when parsing typed member names",
                [("UI/Ugui/Mail/MailWindow.cs", "：")] = "recognises the salutation line of Chinese letters",
                [("UI/Ugui/QdaoServerSelectView.Visuals.cs", "〈")] = "page arrow glyph",
                [("UI/Ugui/QdaoServerSelectView.Visuals.cs", "〉")] = "page arrow glyph",
            };

        [Test]
        public void PlayerVisibleTextComesFromTheLocalizationTable()
        {
            var literals = DiagnosticTextScanner.ChineseLiterals(DiagnosticTextEnglishTests.ClientSources()).ToList();

            string[] violations = literals
                .Where(found => !ExemptFiles.ContainsKey(found.Path) && !ExemptLiterals.ContainsKey((found.Path, found.Literal)))
                .Select(found => $"{found.Path}:{found.Line} \"{found.Literal}\"").ToArray();
            if (violations.Length > 0)
                Assert.Fail("Chinese text is written in client code; take it from the UiText table:\n" + string.Join("\n", violations));

            string[] stale = ExemptFiles.Keys.Where(path => literals.All(found => found.Path != path))
                .Concat(ExemptLiterals.Keys.Where(key => literals.All(found => (found.Path, found.Literal) != key))
                    .Select(key => $"{key.Path} \"{key.Literal}\""))
                .ToArray();
            if (stale.Length > 0)
                Assert.Fail("These exemptions no longer match any source text, remove them:\n" + string.Join("\n", stale));
        }

        // 片段里用反引号代替双引号，免得满屏转义。第一个参数是应当报出的处数。
        [TestCase(1, "label.text = `中文`;", TestName = "PlayerText_StringLiteral")]
        [TestCase(1, "label.text = $`距归元城 {hops} 跳`;", TestName = "PlayerText_InterpolatedLiteral")]
        [TestCase(1, "label.text = name + '：' + value;", TestName = "PlayerText_CharLiteral")]
        [TestCase(0, "label.text = UiText.Get(UiTextIds.A); // 中文注释\n/* `中文` */", TestName = "PlayerText_SkipsComments")]
        [TestCase(0, "[Tooltip(`检视面板说明`)] public float Offset; [Header(`分组`), Tooltip(`说明`)] public int Count;",
            TestName = "PlayerText_SkipsEditorOnlyAttributes")]
        public void ScannerListsChineseLiterals(int expected, string snippet)
        {
            var literals = DiagnosticTextScanner.ChineseLiterals(new[] { ("Sample.cs", snippet.Replace('`', '"')) }).ToList();
            Assert.That(literals.Count, Is.EqualTo(expected), string.Join("\n", literals));
        }
    }
}
