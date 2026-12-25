using System;
using System.Collections.Generic;
using System.IO;
using Chatpb;
using Mailpb;
using MmorpgClient.Core;
using MmorpgClient.Game.Battle;
using MmorpgClient.Game.CityNpc;
using MmorpgClient.Game.Common;
using MmorpgClient.Game.Jubaozhai;
using MmorpgClient.Game.Mail;
using MmorpgClient.Game.Role;
using MmorpgClient.Game.Social;
using MmorpgClient.Game.Team.Voice;
using MmorpgClient.Game.TrialJournal;
using MmorpgClient.Localization;
using MmorpgClient.Localization.Generated;
using MmorpgClient.Table;
using MmorpgClient.UI.Ugui.Attribute;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Gameplay;
using MmorpgClient.UI.Ugui.Skills;
using MmorpgClient.World;
using NUnit.Framework;
using System.Text.RegularExpressions;
using Trade;

namespace MmorpgClient.Tests.EditMode.Localization
{
    /// <summary>
    /// 客户端多语言核心接口、语种包加载、热切换与样板模块双语切换单元测试。
    /// 纯 C# 零 Unity ECall 依赖，可直接通过 Unity EditMode 与离线 Roslyn/.NET 测试脚本运行。
    /// </summary>
    public sealed class LocalizationTests
    {
        // 服务端只发配置表行 ID；测试要的展示文字写进客户端配置表，每个用例结束还原。
        private static readonly TableRowOverlay TableText = new TableRowOverlay();

        [TearDown]
        public void RestoreTableText() => TableText.Restore();

        private string _localizationDir;

        [SetUp]
        public void SetUp()
        {
            _localizationDir = FindStreamingLocalizationDir();
            UiText.ResetForTests(disableAutoProbe: false);
        }

        [TearDown]
        public void TearDown()
        {
            UiText.ResetForTests(disableAutoProbe: false);
        }

        [Test]
        public void LoadsRealZhCnAndEnPacksAndSwitchesCleanly()
        {
            byte[] zhBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.ZhCn)));
            byte[] enBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En)));

            var observedEvents = new List<string>();
            UiText.LanguageChanged += lang => observedEvents.Add(lang);

            UiText.LoadPackBytes(zhBytes);
            Assert.That(UiText.IsLoaded, Is.True);
            Assert.That(UiText.CurrentLanguage, Is.EqualTo(UiLanguageCatalog.ZhCn));
            Assert.That(UiText.SnapshotVersion, Is.EqualTo(1));
            Assert.That(UiText.Get(UiTextIds.COMMON_CONFIRM), Is.EqualTo("确定"));
            Assert.That(UiText.Format(UiTextIds.BATTLE_CHALLENGE_COUNTDOWN_FMT, 15), Is.EqualTo("剩余应答时间:15 秒"));

            UiText.LoadPackBytes(enBytes);
            Assert.That(UiText.CurrentLanguage, Is.EqualTo(UiLanguageCatalog.En));
            Assert.That(UiText.SnapshotVersion, Is.EqualTo(2));
            Assert.That(UiText.Get(UiTextIds.COMMON_CONFIRM), Is.EqualTo("Confirm"));
            Assert.That(UiText.Format(UiTextIds.BATTLE_CHALLENGE_COUNTDOWN_FMT, 15), Is.EqualTo("Time left to respond: 15s"));
            Assert.That(observedEvents, Is.EqualTo(new[] { "zh_cn", "en" }));
        }

        [Test]
        public void TipTextsSwitchBetweenChineseAndEnglishAndFallbackGracefully()
        {
            byte[] zhBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.ZhCn)));
            byte[] enBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En)));

            UiText.LoadPackBytes(zhBytes);
            Assert.That(UiText.GetTip((uint)common_error.KSuccess), Is.EqualTo("成功"));
            Assert.That(UiText.GetTip((uint)login_error.KRoleNameTaken), Is.EqualTo("该角色名已被使用，请换一个"));

            UiText.LoadPackBytes(enBytes);
            Assert.That(UiText.GetTip((uint)common_error.KSuccess), Is.EqualTo("Success"));
            Assert.That(UiText.GetTip((uint)login_error.KRoleNameTaken), Is.EqualTo("This character name is already taken. Please choose another."));
            Assert.That(UiText.GetTip(9999999u), Is.EqualTo("#tip:9999999"));
            Assert.That(UiText.FormatTip(9999999u, new[] { "1" }), Is.Null);
        }

        [Test]
        public void MissingEntryFallsBackFromActiveToDefaultToHashId()
        {
            UiText.ResetForTests(disableAutoProbe: true);

            // 未加载任何包时，安全返回 #id（且 id=0 返回空串）
            Assert.That(UiText.IsLoaded, Is.False);
            Assert.That(UiText.Get(UiTextIds.None), Is.EqualTo(string.Empty));
            Assert.That(UiText.Get(UiTextIds.COMMON_CONFIRM), Is.EqualTo("#100001"));
            Assert.That(UiText.GetOrFallback(UiTextIds.COMMON_CONFIRM, "Fallback"), Is.EqualTo("Fallback"));

            // 先加载默认语种（自动同时成为 fallback 层），再切换一个仅含部分 ID 的英文包
            var zhPack = new LocalePack { LanguageCode = "zh_cn", FormatVersion = 1u };
            zhPack.UiTexts.Add(new LocaleTextEntry { Id = UiTextIds.COMMON_CONFIRM, Text = "确定" });
            zhPack.UiTexts.Add(new LocaleTextEntry { Id = UiTextIds.COMMON_CANCEL, Text = "取消" });
            UiText.LoadPack(zhPack);

            var partialEnPack = new LocalePack { LanguageCode = "en", FormatVersion = 1u };
            partialEnPack.UiTexts.Add(new LocaleTextEntry { Id = UiTextIds.COMMON_CONFIRM, Text = "Confirm" });
            UiText.LoadPack(partialEnPack);

            Assert.That(UiText.Get(UiTextIds.COMMON_CONFIRM), Is.EqualTo("Confirm"));
            Assert.That(UiText.Get(UiTextIds.COMMON_CANCEL), Is.EqualTo("取消"));
            Assert.That(UiText.Get(999999u), Is.EqualTo("#999999"));
        }

        [Test]
        public void MalformedFormatTemplateDoesNotThrow()
        {
            UiText.ResetForTests(disableAutoProbe: true);
            var badPack = new LocalePack { LanguageCode = "zh_cn", FormatVersion = 1u };
            badPack.UiTexts.Add(new LocaleTextEntry { Id = UiTextIds.COMMON_PLAYER_FALLBACK_FMT, Text = "坏模板 {0" });
            badPack.TipTexts.Add(new LocaleTextEntry { Id = 1001u, Text = "坏Tip {1" });
            UiText.LoadPack(badPack);

            Assert.DoesNotThrow(() =>
            {
                Assert.That(UiText.Format(UiTextIds.COMMON_PLAYER_FALLBACK_FMT, 42), Is.EqualTo("坏模板 {0"));
                Assert.That(UiText.FormatTip(1001u, new[] { "x" }), Is.EqualTo("坏Tip {1"));
            });
        }

        [Test]
        public void CurrencyLabelsFollowActiveLanguage()
        {
            // 不显式 LoadPack 时，纯 C# 自动探测默认中文包，与既有单测 100% 兼容
            Assert.That(CurrencyLabels.Name(CurrencyLabels.Gold), Is.EqualTo("银两"));
            Assert.That(CurrencyLabels.Name(CurrencyLabels.Diamond), Is.EqualTo("灵石"));
            Assert.That(CurrencyLabels.Name(CurrencyLabels.BindDiamond), Is.EqualTo("绑定灵石"));
            Assert.That(CurrencyLabels.Name(CurrencyLabels.BindGold), Is.EqualTo("绑定银两"));
            Assert.That(CurrencyLabels.Name(99u), Is.EqualTo("货币"));
            Assert.That(CurrencyLabels.Name(99u, "自定义回退"), Is.EqualTo("自定义回退"));
            Assert.That(CurrencyLabels.Format(1200ul, CurrencyLabels.BindGold), Is.EqualTo("1,200 绑定银两"));

            // 热切到英文包后立即可见英文货币名
            UiText.LoadPackBytes(File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En))));
            Assert.That(CurrencyLabels.Name(CurrencyLabels.Gold), Is.EqualTo("Silver"));
            Assert.That(CurrencyLabels.Name(CurrencyLabels.Diamond), Is.EqualTo("Spirit Stone"));
            Assert.That(CurrencyLabels.Name(CurrencyLabels.BindDiamond), Is.EqualTo("Bound Spirit Stone"));
            Assert.That(CurrencyLabels.Name(CurrencyLabels.BindGold), Is.EqualTo("Bound Silver"));
            Assert.That(CurrencyLabels.Name(99u), Is.EqualTo("Currency"));
            Assert.That(CurrencyLabels.Format(1200ul, CurrencyLabels.BindGold), Is.EqualTo("1,200 Bound Silver"));
        }

        [Test]
        public void RoleNameRulesFollowActiveLanguage()
        {
            // 中文基准（与既有 RoleNameRulesTests / RoleRenameClientTests 契约逐字一致）
            Assert.That(RoleNameRules.TryNormalize("   ", out _, out string zhEmptyErr), Is.False);
            Assert.That(zhEmptyErr, Is.EqualTo("请输入角色名"));
            Assert.That(RoleNameRules.TryNormalize("\uD840", out _, out string zhBrokenErr), Is.False);
            Assert.That(zhBrokenErr, Is.EqualTo("角色名包含无效字符"));
            Assert.That(RoleNameRules.TryNormalize(new string('云', 33), out _, out string zhTooLongErr), Is.False);
            Assert.That(zhTooLongErr, Is.EqualTo("角色名过长"));
            Assert.That(RoleNameRules.RenameTipText((uint)login_error.KRoleNameInvalid, new[] { "2", "12" }),
                Is.EqualTo("角色名需为 2–12 个字，仅限汉字、字母与数字"));
            Assert.That(RoleNameRules.RetryableCreateHint((uint)login_error.KLoginInProgress),
                Is.EqualTo("服务繁忙，请稍后再试创建角色"));

            // 切英文后，预检错误、Tip 文案与可重试建角提示全部即时切换
            UiText.LoadPackBytes(File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En))));
            Assert.That(RoleNameRules.TryNormalize("   ", out _, out string enEmptyErr), Is.False);
            Assert.That(enEmptyErr, Is.EqualTo("Please enter a character name."));
            Assert.That(RoleNameRules.TryNormalize("云中君!", out _, out string enCharsetErr), Is.False);
            Assert.That(enCharsetErr, Is.EqualTo("Character names may only contain Chinese characters, letters, and numbers."));
            Assert.That(RoleNameRules.TryNormalize("\uD840", out _, out string enBrokenErr), Is.False);
            Assert.That(enBrokenErr, Is.EqualTo("Character name contains invalid characters."));
            Assert.That(RoleNameRules.TryNormalize(new string('云', 33), out _, out string enTooLongErr), Is.False);
            Assert.That(enTooLongErr, Is.EqualTo("Character name is too long."));
            Assert.That(RoleNameRules.RenameTipText((uint)login_error.KRoleNameInvalid, new[] { "2", "12" }),
                Is.EqualTo("Character name must be 2-12 characters (Chinese characters, letters, and numbers only)."));
            Assert.That(RoleNameRules.RenameTipText((uint)login_error.KRoleRenameNoCard, null),
                Is.EqualTo("No usable Rename Card found in your bag."));
            Assert.That(RoleNameRules.RenameTipText((uint)login_error.KRoleRenameCooldown, null, 0),
                Is.EqualTo("Rename is on cooldown. Please try again later."));
            Assert.That(RoleNameRules.RenameTipText(987654u, null),
                Is.EqualTo("Character rename failed (tip=987654)."));
            Assert.That(RoleNameRules.RetryableCreateHint((uint)login_error.KLoginInProgress),
                Is.EqualTo("Service is busy. Please try creating your character again later."));
        }

        [Test]
        public void BattleChallengeAndRenameStringsSwitchCleanlyInBothLanguages()
        {
            Assert.That(UiText.Get(UiTextIds.BATTLE_CHALLENGE_TITLE), Is.EqualTo("道友切磋挑战"));
            Assert.That(UiText.Format(UiTextIds.BATTLE_CHALLENGE_BODY_FMT, "青冥剑仙"),
                Is.EqualTo("青冥剑仙 向你发起切磋挑战！"));
            Assert.That(UiText.Get(UiTextIds.ROLE_RENAME_ERR_NOT_IN_GAME), Is.EqualTo("尚未进入游戏，暂时无法改名"));
            Assert.That(UiText.Format(UiTextIds.ROLE_RENAME_SUCCESS_FMT, "清虚道长"),
                Is.EqualTo("角色名已修改为 清虚道长"));

            UiText.LoadPackBytes(File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En))));
            Assert.That(UiText.Get(UiTextIds.BATTLE_CHALLENGE_TITLE), Is.EqualTo("Friendly Duel Challenge"));
            Assert.That(UiText.Format(UiTextIds.BATTLE_CHALLENGE_BODY_FMT, "Qingming"),
                Is.EqualTo("Qingming has challenged you to a duel!"));
            Assert.That(UiText.Get(UiTextIds.ROLE_RENAME_ERR_NOT_IN_GAME), Is.EqualTo("Not in game yet. Cannot rename right now."));
            Assert.That(UiText.Format(UiTextIds.ROLE_RENAME_SUCCESS_FMT, "Qingxu"),
                Is.EqualTo("Character renamed to Qingxu."));
        }

        [Test]
        public void LaunchArgumentsParsesLangOverride()
        {
            Assert.That(ClientLaunchArguments.ParseLanguageOverride(new[] { "game.exe", "-lang", "en" }), Is.EqualTo("en"));
            Assert.That(ClientLaunchArguments.ParseLanguageOverride(new[] { "game.exe", "-lang=zh_cn" }), Is.EqualTo("zh_cn"));
            Assert.That(ClientLaunchArguments.ParseLanguageOverride(new[] { "game.exe", "-zone", "1" }), Is.Null);
        }

        [Test]
        public void LanguageCatalogNormalizesUnknownAndCaseInsensitiveCodes()
        {
            Assert.That(UiLanguageCatalog.NormalizeOrDefault("EN"), Is.EqualTo("en"));
            Assert.That(UiLanguageCatalog.NormalizeOrDefault(" zh_CN "), Is.EqualTo("zh_cn"));
            Assert.That(UiLanguageCatalog.NormalizeOrDefault("fr_fr"), Is.EqualTo(UiLanguageCatalog.DefaultLanguage));
            Assert.That(UiLanguageCatalog.NormalizeOrDefault(null), Is.EqualTo(UiLanguageCatalog.DefaultLanguage));
            Assert.That(UiLanguageCatalog.BinaryFileName("en"), Is.EqualTo("locale_en.pb"));
            Assert.That(UiLanguageCatalog.BinaryFileName("unknown"), Is.EqualTo("locale_zh_cn.pb"));
        }

        [Test]
        public void ConfigTableLocalizationAppliesAndHotSwitchesAcrossRealTables()
        {
            string tablesDir = Path.Combine(Path.GetDirectoryName(_localizationDir), "Tables");
            PetTableManager.Instance.Load(tablesDir, useBinary: true);
            EquipSlotTableManager.Instance.Load(tablesDir, useBinary: true);

            byte[] zhBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.ZhCn)));
            byte[] enBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En)));

            UiText.LoadPackBytes(zhBytes);
            int zhApplied = TableLocalizationApplier.ApplyToLoadedTables();
            Assert.That(zhApplied, Is.GreaterThan(0));
            Assert.That(PetTableManager.Instance.FindById(6u).Name, Is.EqualTo("绛铃"));
            Assert.That(EquipSlotTableManager.Instance.FindById(3u).Name, Is.EqualTo("武器"));

            UiText.LoadPackBytes(enBytes);
            TableLocalizationApplier.ApplyToLoadedTables();
            Assert.That(PetTableManager.Instance.FindById(6u).Name, Is.EqualTo("Crimson Bell"));
            Assert.That(EquipSlotTableManager.Instance.FindById(3u).Name, Is.EqualTo("Weapon"));

            UiText.LoadPackBytes(zhBytes);
            TableLocalizationApplier.ApplyToLoadedTables();
            Assert.That(PetTableManager.Instance.FindById(6u).Name, Is.EqualTo("绛铃"));
            Assert.That(EquipSlotTableManager.Instance.FindById(3u).Name, Is.EqualTo("武器"));
        }

        [Test]
        public void ServerSystemMailAndNoticeTokensResolveAndPreventPlayerSpoofing()
        {
            byte[] zhBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.ZhCn)));
            byte[] enBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En)));
            UiText.LoadPackBytes(zhBytes);

            // 1. 服务端系统邮件（模板令牌 + 配置表单元格令牌 + 传统纯文本向后兼容）
            var rankMail = MailClient.Map(new MailView
            {
                MailId = 1001UL,
                Kind = MailKind.System,
                Title = "@@i18n:201001",
                Body = "@@i18n:201002",
            });
            var tourneyMail = MailClient.Map(new MailView
            {
                MailId = 1002UL,
                Kind = MailKind.Personal,
                Title = "@@i18n:tbl:TournamentReward:1:mail_title",
                Body = "@@i18n:tbl:TournamentReward:1:mail_body",
            });
            var legacyMail = MailClient.Map(new MailView
            {
                MailId = 1003UL,
                Kind = MailKind.System,
                Title = "传统中文活动标题",
                Body = "传统中文活动正文",
            });

            Assert.That(rankMail.Title, Is.EqualTo("排行榜结算奖励"));
            Assert.That(rankMail.Sender, Is.EqualTo("系统来信"));
            Assert.That(tourneyMail.Title, Is.EqualTo("群仙问道赛·全服总冠军奖励"));
            Assert.That(legacyMail.Title, Is.EqualTo("传统中文活动标题"));

            // 2. 服务端全服系统公告（Sender=0 展开令牌）vs 普通玩家聊天（严禁展开防伪造）
            var social = new SocialState();
            social.Reset(888UL);
            social.ApplyPushed(SocialChannel.World, new ChatMessage
            {
                SenderPlayerId = 0UL,
                Channel = ChatChannelType.World,
                Content = "@@i18n:200004|青风\\|一|墨渊|3|3",
                SendTimeMs = 1000L,
            });
            social.ApplyPushed(SocialChannel.World, new ChatMessage
            {
                SenderPlayerId = 999UL,
                Channel = ChatChannelType.World,
                Content = "@@i18n:200004|伪造者|目标|3|3",
                SendTimeMs = 2000L,
            });

            var worldMsgs = social.Messages(SocialChannel.World);
            Assert.That(worldMsgs[0].Text, Is.EqualTo("【金帖生死状】青风|一 向 墨渊 掷出金帖生死状（3V3），名动天墉，点击观战！"));
            Assert.That(worldMsgs[1].Text, Is.EqualTo("@@i18n:200004|伪造者|目标|3|3"));

            // 3. 热切英文后，已有系统邮件与系统公告同步刷新，普通玩家消息不变
            UiText.LoadPackBytes(enBytes);
            rankMail.RefreshLocalized();
            tourneyMail.RefreshLocalized();
            legacyMail.RefreshLocalized();
            social.RefreshLocalizedMessages();

            Assert.That(rankMail.Title, Is.EqualTo("Ranking Settlement Reward"));
            Assert.That(rankMail.Sender, Is.EqualTo("System Mail"));
            Assert.That(tourneyMail.Title, Is.EqualTo("Immortal Tournament · Grand Champion Reward"));
            Assert.That(legacyMail.Title, Is.EqualTo("传统中文活动标题"));
            Assert.That(social.Messages(SocialChannel.World)[0].Text,
                Is.EqualTo("[Golden Duel] 青风|一 issued a Golden Challenge to 墨渊 (3v3)! Tap to spectate!"));
            Assert.That(social.Messages(SocialChannel.World)[1].Text,
                Is.EqualTo("@@i18n:200004|伪造者|目标|3|3"));
        }

        [Test]
        public void LocalizationCacheInvalidatesAndRebuildsAcrossStaticModelsOnLanguageSwitch()
        {
            byte[] zhBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.ZhCn)));
            byte[] enBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En)));

            UiText.DefaultStore.LoadPackBytes(zhBytes);
            string[] zhTabs1 = BattleSkillBanModels.CategoryTabLabels;
            string[] zhTabs2 = BattleSkillBanModels.CategoryTabLabels;
            Assert.That(ReferenceEquals(zhTabs1, zhTabs2), Is.True, "Steady-state reads must reuse the cached instance without allocating.");
            string zhTab0 = zhTabs1[0];
            string zhNpc0 = CityNpcCatalog.Npcs[0].Name;
            string zhJubaoTab0 = OfficialShopCatalogModel.TabTitles[0];

            UiText.DefaultStore.LoadPackBytes(enBytes);
            string[] enTabs = BattleSkillBanModels.CategoryTabLabels;
            Assert.That(ReferenceEquals(zhTabs1, enTabs), Is.False, "Language switch must invalidate UiLocalizationCache.");
            Assert.That(enTabs[0], Is.Not.EqualTo(zhTab0));
            Assert.That(CityNpcCatalog.Npcs[0].Name, Is.Not.EqualTo(zhNpc0));
            Assert.That(OfficialShopCatalogModel.TabTitles[0], Is.Not.EqualTo(zhJubaoTab0));

            UiText.DefaultStore.LoadPackBytes(zhBytes);
            Assert.That(BattleSkillBanModels.CategoryTabLabels[0], Is.EqualTo(zhTab0));
            Assert.That(CityNpcCatalog.Npcs[0].Name, Is.EqualTo(zhNpc0));
            Assert.That(OfficialShopCatalogModel.TabTitles[0], Is.EqualTo(zhJubaoTab0));
        }

        [Test]
        public void EnglishPackReaches100PercentCoverageWithZeroCjkFallback()
        {
            var cjk = new Regex(@"[\u4e00-\u9fff]", RegexOptions.Compiled);
            byte[] enBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En)));
            var enPack = LocalePack.Parser.ParseFrom(enBytes);

            Assert.That(enPack.UiTexts.Count, Is.GreaterThanOrEqualTo(9000));
            Assert.That(enPack.TipTexts.Count, Is.GreaterThanOrEqualTo(600));
            Assert.That(enPack.TableTexts.Count, Is.GreaterThanOrEqualTo(1700));

            int cjkHits = 0;
            foreach (var e in enPack.UiTexts)
                if (cjk.IsMatch(e.Text ?? string.Empty)) cjkHits++;
            foreach (var e in enPack.TipTexts)
                if (cjk.IsMatch(e.Text ?? string.Empty)) cjkHits++;
            foreach (var e in enPack.TableTexts)
                if (cjk.IsMatch(e.Text ?? string.Empty)) cjkHits++;

            Assert.That(cjkHits, Is.EqualTo(0), "English locale pack should have 0 untranslated CJK fallback strings.");

            string manifestJson = File.ReadAllText(Path.Combine(_localizationDir, "locale_manifest.json"));
            Assert.That(manifestJson, Does.Contain("\"ui_fallback_count\": 0"));
            Assert.That(manifestJson, Does.Contain("\"tip_fallback_count\": 0"));
            Assert.That(manifestJson, Does.Contain("\"table_fallback_count\": 0"));
        }

        [Test]
        public void OfficialShopSkuTitleFollowsTheClientLanguage()
        {
            LoadEnglishPack();
            var talismans = TableText.Describe(new OfficialSkuView { GrantItemConfigId = 3409u, GrantItemCount = 2u },
                new ItemTable { Id = 3409u, Name = "Unseal Talisman" });
            Assert.That(OfficialShopCatalogModel.SkuTitle(talismans), Is.EqualTo("Unseal Talisman × 2"));
            Assert.That(OfficialShopCatalogModel.SkuTitle(new OfficialSkuView { GrantCurrencyType = 1u, GrantCurrencyAmount = 300UL }),
                Is.EqualTo("300 " + UiText.Get(UiTextIds.CURRENCY_DIAMOND)));
        }

        [Test]
        public void CityNpcDeriveBuildStyleTagUsesDimensionIdInEnglish()
        {
            LoadEnglishPack();
            var panel = new global::AttributePanelInfo { Level = 60 };
            panel.Dimensions.Add(TableText.Describe(new global::AttributeDimensionInfo { DimensionId = 101u, Allocated = 5 }, new AttributeDimensionTable { Id = 101u, Name = "Constitution" }));
            panel.Dimensions.Add(TableText.Describe(new global::AttributeDimensionInfo { DimensionId = 102u, Allocated = 5 }, new AttributeDimensionTable { Id = 102u, Name = "Spirit" }));
            panel.Dimensions.Add(TableText.Describe(new global::AttributeDimensionInfo { DimensionId = 103u, Allocated = 45 }, new AttributeDimensionTable { Id = 103u, Name = "Strength" }));
            panel.Dimensions.Add(TableText.Describe(new global::AttributeDimensionInfo { DimensionId = 104u, Allocated = 5 }, new AttributeDimensionTable { Id = 104u, Name = "Agility" }));

            Assert.That(CityNpcCatalog.DeriveBuildStyleTag(panel), Is.EqualTo(UiText.Get(UiTextIds.GAME_CITYNPC_0251)));

            panel.Dimensions[1].Allocated = 80;
            Assert.That(CityNpcCatalog.DeriveBuildStyleTag(panel), Is.EqualTo(UiText.Get(UiTextIds.GAME_CITYNPC_0252)));
        }

        [Test]
        public void AttributePanelResolvePrimaryPoolUsesDimensionIdInEnglish()
        {
            LoadEnglishPack();
            var panel = new global::AttributePanelInfo();
            panel.Pools.Add(TableText.Describe(new global::AttributePoolInfo { PoolId = 2u }, new AttributePoolTable { Id = 2u, Name = "Affinity Pool" }));
            panel.Pools.Add(TableText.Describe(new global::AttributePoolInfo { PoolId = 1u }, new AttributePoolTable { Id = 1u, Name = "Core Stats Pool" }));
            panel.Dimensions.Add(TableText.Describe(new global::AttributeDimensionInfo { PoolId = 2u, DimensionId = 201u }, new AttributeDimensionTable { Id = 201u, Name = "Metal" }));
            panel.Dimensions.Add(TableText.Describe(new global::AttributeDimensionInfo { PoolId = 1u, DimensionId = 101u }, new AttributeDimensionTable { Id = 101u, Name = "Constitution" }));

            var primary = AttributePanel.ResolvePrimaryAttributePool(panel);
            Assert.That(primary, Is.Not.Null);
            Assert.That(primary.PoolId, Is.EqualTo(1u));
        }

        [Test]
        public void TrialJournalBagFullPhaseUsesErrorTipIdInEnglish()
        {
            LoadEnglishPack();
            var snap = new global::TrialJournalSnapshot { Available = true, CanOperate = true, VoucherBalance = 1ul };
            var bagFull = TrialJournalUiState.Evaluate(
                snap, false, false, true, false,
                "Inventory has no free slots.", true,
                TrialJournalNavTab.Overview, 0u,
                (uint)trial_journal_error.KTrialJournalBagFull);
            Assert.That(bagFull.Phase, Is.EqualTo(TrialJournalVisualPhase.BagFullError));

            // 即使错误文案里带 "bag"/"背包"，tip 码不是 KTrialJournalBagFull 时也不得误判为 BagFullError
            var otherErr = TrialJournalUiState.Evaluate(
                snap, false, false, true, false,
                "Your bag request failed", true,
                TrialJournalNavTab.Overview, 0u,
                (uint)common_error.KInvalidParameter);
            Assert.That(otherErr.Phase, Is.Not.EqualTo(TrialJournalVisualPhase.BagFullError));
        }

        [Test]
        public void SkillBookCategoryFlagsWorkInEnglish()
        {
            LoadEnglishPack();
            Assert.That(new SkillDefinition { category = "障碍" }.IsObstacle, Is.True);
            Assert.That(new SkillDefinition { category = "obstacle" }.IsObstacle, Is.True);
            Assert.That(new SkillDefinition { category = "control" }.IsObstacle, Is.True);
            Assert.That(new SkillDefinition { category = "辅助" }.IsSupport, Is.True);
            Assert.That(new SkillDefinition { category = "治疗" }.IsSupport, Is.True);
            Assert.That(new SkillDefinition { category = "support" }.IsSupport, Is.True);
            Assert.That(new SkillDefinition { category = "heal" }.IsSupport, Is.True);
            Assert.That(new SkillDefinition { category = "attack" }.IsObstacle, Is.False);
            Assert.That(new SkillDefinition { category = "attack" }.IsSupport, Is.False);
        }

        [Test]
        public void BattleGenericMonsterNameDetectionWorksInEnglish()
        {
            LoadEnglishPack();
            Assert.That(BattleArtCatalog.IsGenericMonsterName(""), Is.True);
            Assert.That(BattleArtCatalog.IsGenericMonsterName(null), Is.True);
            Assert.That(BattleArtCatalog.IsGenericMonsterName("野怪"), Is.True);
            Assert.That(BattleArtCatalog.IsGenericMonsterName("@@i18n:202016"), Is.True);
            Assert.That(BattleArtCatalog.IsGenericMonsterName(UiText.Get(UiTextIds.SERVER_BATTLE_MONSTER_FALLBACK_NAME)), Is.True);
            Assert.That(BattleArtCatalog.IsGenericMonsterName("Crimson Fiend"), Is.False);
        }

        [Test]
        public void ServerTextNestedTableTokensAndNewServerTokensResolveInZhAndEn()
        {
            var cjk = new Regex(@"[\u4e00-\u9fff]", RegexOptions.Compiled);
            byte[] zhBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.ZhCn)));
            byte[] enBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En)));

            string nestedToken = $"@@i18n:{UiTextIds.SERVER_FESTIVAL_BEAST_CATALOG_DESC_FMT}|@@i18n:tbl:Pet:6:name|3";
            string nonRecursiveToken = $"@@i18n:{UiTextIds.SERVER_FESTIVAL_BEAST_CATALOG_DESC_FMT}|@@i18n:{UiTextIds.SERVER_SCHEME_DEFAULT_1}|3";
            string festivalNameToken = $"@@i18n:{UiTextIds.SERVER_FESTIVAL_BEAST_NAME}";
            string telegraphToken = $"@@i18n:{UiTextIds.SERVER_BATTLE_TELEGRAPH_SPRING_HEAVY_CHARGE}";
            string travelPassPremiumToken = $"@@i18n:{UiTextIds.SERVER_TRAVEL_PASS_CATALOG_PREMIUM_DESC}";
            string travelPassFreeToken = $"@@i18n:{UiTextIds.SERVER_TRAVEL_PASS_CATALOG_FREE_DESC_FMT}|3";
            string scheme1Token = $"@@i18n:{UiTextIds.SERVER_SCHEME_DEFAULT_1}";

            // 1. 中文语种
            UiText.LoadPackBytes(zhBytes);
            string zhNested = UiText.ResolveServerText(nestedToken);
            Assert.That(zhNested, Does.Contain("绛铃"));
            Assert.That(zhNested, Does.Contain("3"));
            Assert.That(zhNested, Does.Not.Contain(UiText.WireTokenPrefix));

            // 仅展开一层 @@i18n:tbl:，不递归展开普通 @@i18n:
            string zhNonRecursive = UiText.ResolveServerText(nonRecursiveToken);
            Assert.That(zhNonRecursive, Does.Contain($"@@i18n:{UiTextIds.SERVER_SCHEME_DEFAULT_1}"));

            string zhFestival = UiText.ResolveServerText(festivalNameToken);
            string zhTelegraph = UiText.ResolveServerText(telegraphToken);
            string zhPassPremium = UiText.ResolveServerText(travelPassPremiumToken);
            string zhPassFree = UiText.ResolveServerText(travelPassFreeToken);
            string zhScheme1 = UiText.ResolveServerText(scheme1Token);
            Assert.That(zhFestival, Does.Not.StartWith("#").And.Not.Contain(UiText.WireTokenPrefix));
            Assert.That(zhTelegraph, Does.Not.StartWith("#").And.Not.Contain(UiText.WireTokenPrefix));
            Assert.That(zhPassPremium, Does.Not.StartWith("#").And.Not.Contain("元").And.Not.Contain("￥").And.Not.Contain("RMB"));
            Assert.That(zhPassFree, Does.Not.StartWith("#").And.Contain("3").And.Not.Contain("元").And.Not.Contain("￥"));
            Assert.That(zhScheme1, Is.EqualTo("方案一"));

            // 2. 英文语种
            UiText.LoadPackBytes(enBytes);
            string enNested = UiText.ResolveServerText(nestedToken);
            Assert.That(enNested, Does.Contain("Crimson Bell"));
            Assert.That(enNested, Does.Contain("3"));
            Assert.That(enNested, Does.Not.Contain(UiText.WireTokenPrefix));
            Assert.That(cjk.IsMatch(enNested), Is.False);

            string enFestival = UiText.ResolveServerText(festivalNameToken);
            string enTelegraph = UiText.ResolveServerText(telegraphToken);
            string enPassPremium = UiText.ResolveServerText(travelPassPremiumToken);
            string enPassFree = UiText.ResolveServerText(travelPassFreeToken);
            string enScheme1 = UiText.ResolveServerText(scheme1Token);
            Assert.That(enFestival, Is.Not.EqualTo(zhFestival));
            Assert.That(enTelegraph, Is.Not.EqualTo(zhTelegraph));
            Assert.That(enPassPremium, Is.Not.EqualTo(zhPassPremium));
            Assert.That(enPassFree, Does.Contain("3"));
            Assert.That(enScheme1, Is.Not.EqualTo(zhScheme1));
            Assert.That(cjk.IsMatch(enFestival), Is.False);
            Assert.That(cjk.IsMatch(enTelegraph), Is.False);
            Assert.That(cjk.IsMatch(enPassPremium), Is.False);
            Assert.That(cjk.IsMatch(enPassFree), Is.False);
            Assert.That(cjk.IsMatch(enScheme1), Is.False);

            // 3. 普通玩家消息（allowLocalizedToken: false）严禁解析任何令牌
            Assert.That(UiText.ResolveServerText(nestedToken, allowLocalizedToken: false), Is.EqualTo(nestedToken));
            Assert.That(UiText.ResolveServerText("@@i18n:tbl:Pet:6:name", allowLocalizedToken: false), Is.EqualTo("@@i18n:tbl:Pet:6:name"));
            Assert.That(UiText.ResolveServerText(scheme1Token, allowLocalizedToken: false), Is.EqualTo(scheme1Token));
        }

        [Test]
        public void JubaozhaiSubcategoryCodeSurvivesLanguageSwitch()
        {
            byte[] zhBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.ZhCn)));
            byte[] enBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En)));

            UiText.LoadPackBytes(zhBytes);
            var state = new JubaozhaiState();
            state.SetCategory(JubaozhaiCategory.SummoningOrder);
            state.SetSubcategory("元灵召唤令");
            Assert.That(state.SubcategoryCode, Is.EqualTo(2u));
            string zhLabel = state.Subcategory;
            Assert.That(JubaozhaiCatalog.SubcategoryExactSpriteKey(JubaozhaiCategory.SummoningOrder, state.SubcategoryCode),
                Is.EqualTo("subcategory-summon-1"));

            // 切到英文后，协议码保持 2 不变，展示文案自动切为英文，切图键仍稳定映射
            UiText.LoadPackBytes(enBytes);
            Assert.That(state.SubcategoryCode, Is.EqualTo(2u));
            Assert.That(state.Subcategory, Is.Not.EqualTo(zhLabel));
            Assert.That(JubaozhaiCatalog.SubcategoryExactSpriteKey(JubaozhaiCategory.SummoningOrder, state.SubcategoryCode),
                Is.EqualTo("subcategory-summon-1"));

            // 英文语种下按稳定 code 切换子类同样生效
            state.SetCategory(JubaozhaiCategory.Weapon);
            state.SetSubcategoryCode(3u);
            Assert.That(state.SubcategoryCode, Is.EqualTo(3u));
            Assert.That(JubaozhaiCatalog.SubcategoryExactSpriteKey(JubaozhaiCategory.Weapon, 3u),
                Is.EqualTo("subcategory-weapon-2"));
        }

        [Test]
        public void GameplayExactLetteringUsesStableIdsAndFallsBackToTmpInNonChinese()
        {
            Assert.That(GameplayWindow.TryResolveOriginalLettering(UiTextIds.UI_BATTLE_0091, UiLanguageCatalog.ZhCn,
                out string key, out float w, out float h), Is.True);
            Assert.That(key, Is.EqualTo("exact-fixed-0"));
            Assert.That(w, Is.GreaterThan(0f));
            Assert.That(h, Is.GreaterThan(0f));

            Assert.That(GameplayWindow.TryResolveOriginalLettering(UiTextIds.UI_GAMEPLAY_0913, UiLanguageCatalog.ZhCn,
                out string joinKey, out _, out _), Is.True);
            Assert.That(joinKey, Is.EqualTo("exact-fixed-18"));

            // 非中文语种自动退回 TMP 文本渲染
            Assert.That(GameplayWindow.TryResolveOriginalLettering(UiTextIds.UI_BATTLE_0091, UiLanguageCatalog.En,
                out _, out _, out _), Is.False);
            Assert.That(GameplayWindow.TryResolveOriginalLettering(UiTextIds.None, UiLanguageCatalog.ZhCn,
                out _, out _, out _), Is.False);
        }

        [Test]
        public void QdaoCharacterCatalogPropertiesRefreshOnLanguageSwitch()
        {
            byte[] zhBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.ZhCn)));
            byte[] enBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En)));

            UiText.LoadPackBytes(zhBytes);
            string zhAll0 = QdaoCharacterCatalog.All[0].Name;
            string zhOrig0 = QdaoCharacterCatalog.OriginalAll[0].Name;
            string zhRetained0 = QdaoCharacterCatalog.RetainedOriginalAll[0].Name;
            string zhCreation0 = QdaoCharacterCatalog.CreationOriginalAll[0].Name;

            UiText.LoadPackBytes(enBytes);
            Assert.That(QdaoCharacterCatalog.All[0].Name, Is.Not.EqualTo(zhAll0));
            Assert.That(QdaoCharacterCatalog.OriginalAll[0].Name, Is.Not.EqualTo(zhOrig0));
            Assert.That(QdaoCharacterCatalog.RetainedOriginalAll[0].Name, Is.Not.EqualTo(zhRetained0));
            Assert.That(QdaoCharacterCatalog.CreationOriginalAll[0].Name, Is.Not.EqualTo(zhCreation0));

            UiText.LoadPackBytes(zhBytes);
            Assert.That(QdaoCharacterCatalog.All[0].Name, Is.EqualTo(zhAll0));
            Assert.That(QdaoCharacterCatalog.OriginalAll[0].Name, Is.EqualTo(zhOrig0));
            Assert.That(QdaoCharacterCatalog.RetainedOriginalAll[0].Name, Is.EqualTo(zhRetained0));
            Assert.That(QdaoCharacterCatalog.CreationOriginalAll[0].Name, Is.EqualTo(zhCreation0));
        }

        [Test]
        public void TeamVoiceStringsFollowTheSelectedLanguage()
        {
            Assert.That(TeamVoiceStrings.JoinVoice, Is.EqualTo("开启语音"));
            Assert.That(TeamVoiceStrings.JoinFailed("timeout"), Is.EqualTo("加入语音失败：timeout"));
            Assert.That(TeamVoiceStrings.JoinFailed(" "), Is.EqualTo("加入语音失败"));
            Assert.That(TeamVoiceStrings.FormatServerTip((uint)common_error.KFeatureUnavailable), Is.EqualTo("当前区服暂未开放组队语音"));
            Assert.That(TeamVoiceStrings.FormatServerTip(987654u), Is.EqualTo("语音凭证获取失败(987654)"));

            LoadEnglishPack();
            Assert.That(TeamVoiceStrings.JoinVoice, Is.EqualTo("Join Voice"));
            Assert.That(TeamVoiceStrings.JoinFailed("timeout"), Is.EqualTo("Failed to join voice: timeout"));
            Assert.That(TeamVoiceStrings.FormatServerTip(987654u), Is.EqualTo("Voice credential error (987654)"));
        }

        [Test]
        public void SwitchingPacksMapsEachShownTextObjectToItsOwnEntry()
        {
            byte[] zhBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.ZhCn)));
            byte[] enBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En)));
            UiLocalizationStore store = UiText.DefaultStore;
            Assert.That(store.SwitchActivePackBytes(zhBytes), Is.Empty); // 首次加载：界面上还没有旧语种的文字

            // 两条中文都是「关闭」，英文一个 Close、一个 Off：认的是标签上的字符串对象，不是内容。
            string shownClose = UiText.Get(UiTextIds.COMMON_CLOSE);
            string shownOff = UiText.Get(UiTextIds.UI_CORELOOP_0378);
            string shownTip = UiText.GetTip((uint)common_error.KSuccess);
            Assert.That(shownOff, Is.EqualTo(shownClose));

            IReadOnlyDictionary<string, string> toEnglish = store.SwitchActivePackBytes(enBytes);
            Assert.That(toEnglish[shownClose], Is.EqualTo("Close"));
            Assert.That(toEnglish[shownOff], Is.EqualTo("Off"));
            Assert.That(toEnglish[shownTip], Is.EqualTo("Success"));
            Assert.That(toEnglish.ContainsKey(new string('关', 1) + "闭"), Is.False); // 内容相同、不是表里取出的文字，不换

            string shownEnglish = toEnglish[shownOff];
            IReadOnlyDictionary<string, string> backToChinese = store.SwitchActivePackBytes(zhBytes);
            Assert.That(ReferenceEquals(backToChinese[shownEnglish], UiText.Get(UiTextIds.UI_CORELOOP_0378)), Is.True);
            Assert.That(backToChinese[shownEnglish], Is.EqualTo("关闭"));
        }

        [Test]
        public void PetArtNamesAndCopiedSkillTextFollowTheLanguage()
        {
            string tablesDir = Path.Combine(Path.GetDirectoryName(_localizationDir), "Tables");
            PetTableManager.Instance.Load(tablesDir, useBinary: true);
            SkillTableManager.Instance.Load(tablesDir, useBinary: true);
            byte[] zhBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.ZhCn)));
            byte[] enBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En)));
            UiText.LoadPackBytes(zhBytes);
            TableLocalizationApplier.ApplyToLoadedTables();

            // 美术目录里的中文名只在没有宠物编号时才用；有编号就跟 Pet 表走。
            var pet = new QdaoPetCatalog.Entry { displayName = "绛铃", petTableIds = new[] { 6u } };
            var costume = new QdaoPetCatalog.Entry { displayName = "绛铃·春装" };
            // 技能书快照把表里的名字、说明和来源角标抄了一份，切语种后要换掉。
            var copied = new SkillDefinition
            {
                id = 1101u, abilityKind = 3u,
                name = SkillTableManager.Instance.FindById(1101u).Name,
                description = SkillTableManager.Instance.FindById(1101u).Description,
                originLabel = UiText.Get(UiTextIds.GAME_SKILLS_0055),
            };
            string chineseOrigin = copied.originLabel;

            UiText.LoadPackBytes(enBytes);
            TableLocalizationApplier.ApplyToLoadedTables();
            Assert.That(pet.PlayerFacingName, Is.EqualTo("Crimson Bell"));
            Assert.That(costume.PlayerFacingName, Is.EqualTo("绛铃·春装"));
            MmorpgClient.Game.Skills.SkillBookMapper.RelocalizeTableText(copied);
            Assert.That(copied.name, Is.EqualTo("Breaker's Edge"));
            Assert.That(copied.description, Is.EqualTo(SkillTableManager.Instance.FindById(1101u).Description));
            Assert.That(copied.originLabel, Is.EqualTo(UiText.Get(UiTextIds.GAME_SKILLS_0055)).And.Not.EqualTo(chineseOrigin));

            UiText.LoadPackBytes(zhBytes);
            TableLocalizationApplier.ApplyToLoadedTables();
            MmorpgClient.Game.Skills.SkillBookMapper.RelocalizeTableText(copied);
            Assert.That(pet.PlayerFacingName, Is.EqualTo("绛铃"));
            Assert.That(copied.name, Is.EqualTo("破阵惊锋"));
            Assert.That(copied.originLabel, Is.EqualTo(chineseOrigin));
        }

        [Test]
        public void FirstPackLoadReplacesPlaceholderIdsOnExistingLabels()
        {
            ClientLocalizationBootstrap.ResetForTests(disableAutoProbe: true);
            string placeholder = UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWPRIVACY_0002);
            Assert.That(placeholder, Is.EqualTo($"#{UiTextIds.UI_QDAOSERVERSELECTVIEWPRIVACY_0002}"));

            var go = new UnityEngine.GameObject("WebGLPlaceholderLabelTest");
            try
            {
                var label = go.AddComponent<TMPro.TextMeshProUGUI>();
                label.text = placeholder;

                Assert.That(ClientLocalizationBootstrap.TryLoadLanguageFromDirectory(_localizationDir, UiLanguageCatalog.ZhCn), Is.True);
                Assert.That(label.text, Is.EqualTo(UiText.Get(UiTextIds.UI_QDAOSERVERSELECTVIEWPRIVACY_0002)));
                Assert.That(label.text, Does.Not.StartWith("#"));

                Assert.That(ClientLocalizationBootstrap.TryResolvePlaceholderText("#0", out _), Is.False);
                Assert.That(ClientLocalizationBootstrap.TryResolvePlaceholderText("#abc", out _), Is.False);
                Assert.That(ClientLocalizationBootstrap.TryResolvePlaceholderText("plain", out _), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private void LoadEnglishPack()
        {
            byte[] enBytes = File.ReadAllBytes(Path.Combine(_localizationDir, UiLanguageCatalog.BinaryFileName(UiLanguageCatalog.En)));
            UiText.LoadPackBytes(enBytes);
        }

        private static string FindStreamingLocalizationDir()
        {
            string[] roots = { Environment.CurrentDirectory, AppDomain.CurrentDomain.BaseDirectory };
            foreach (string root in roots)
            {
                string current = root;
                for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(current); depth++)
                {
                    string direct = Path.Combine(current, "Assets", "StreamingAssets", "Localization");
                    if (Directory.Exists(direct))
                        return direct;
                    string nested = Path.Combine(current, "mmorpg-client", "Assets", "StreamingAssets", "Localization");
                    if (Directory.Exists(nested))
                        return nested;
                    current = Directory.GetParent(current)?.FullName;
                }
            }
            Assert.Fail("Could not locate Assets/StreamingAssets/Localization directory.");
            return null;
        }
    }
}
