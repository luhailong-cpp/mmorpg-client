using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MmorpgClient.Game.Battle.Presentation;
using MmorpgClient.Localization;
using MmorpgClient.UI.Ugui.Battle;
using MmorpgClient.UI.Ugui.Skills;
using NUnit.Framework;
using UnityEngine;

namespace MmorpgClient.Tests.EditMode.Battle
{
    /// <summary>
    /// 战斗技能面板纯逻辑:分组只看快照的 skill_table_ids 与 runtime_skills,
    /// 能否施放只认服务端回填的 skill_block_reasons,原因码到文案的映射不落空。
    /// </summary>
    public sealed class BattleSkillPanelLogicTests
    {
        private static readonly Dictionary<uint, SkillDefinition> Definitions = new()
        {
            [10001u] = new SkillDefinition { id = 10001u, type = "active", category = "attack", actionTags = 1u },
            [10002u] = new SkillDefinition { id = 10002u, type = "active", category = "obstacle" },
            [10003u] = new SkillDefinition { id = 10003u, type = "active", category = "support" },
            [13005u] = new SkillDefinition { id = 13005u, type = "passive" },
        };

        private static SkillDefinition Find(uint skillId) => Definitions.TryGetValue(skillId, out var definition) ? definition : null;

        [Test]
        public void BuildEntries_GroupsActivesAndListsRuntimeOnlySkillsAsReadOnly()
        {
            var actor = new BattleActorState { ActorId = 1001ul };
            actor.SkillTableIds.AddRange(new[] { 10003u, 10002u, 10001u, 10004u, 10001u });
            actor.RuntimeSkills.AddRange(new[] { 13006u, 10002u, 13005u }); // 10002 已在可施放列表里,不重复列为只读
            actor.SkillBlockReasons[10002u] = eBattleSkillBlockReason.BattleSkillBlockSealedActive;

            var entries = BattleSkillPanelLogic.BuildEntries(actor, Find);

            Assert.That(entries.Select(e => e.SkillId), Is.EqualTo(new[] { 10001u, 10004u, 10002u, 10003u, 13005u, 13006u }));
            Assert.That(entries.Select(e => e.Group), Is.EqualTo(new[]
            {
                BattleSkillPanelLogic.Group.Attack,
                BattleSkillPanelLogic.Group.Attack, // 查不到展示元数据的主动技能归攻击组
                BattleSkillPanelLogic.Group.Obstacle,
                BattleSkillPanelLogic.Group.Support,
                BattleSkillPanelLogic.Group.Passive,
                BattleSkillPanelLogic.Group.Passive,
            }));
            Assert.That(entries.Select(e => e.Castable), Is.EqualTo(new[] { true, true, false, true, false, false }));
            Assert.That(entries[2].BlockReason, Is.EqualTo(eBattleSkillBlockReason.BattleSkillBlockSealedActive));
            Assert.That(BattleSkillPanelLogic.BuildEntries(null, Find), Is.Empty);
        }

        [Test]
        public void BlockReasonText_ShowsServerReasonAndFallsBackForUnknownCodes()
        {
            Assert.That(BattleSkillPanelLogic.BlockReasonText(eBattleSkillBlockReason.BattleSkillBlockNone, 0u), Is.Empty);
            Assert.That(BattleSkillPanelLogic.BlockReasonText(eBattleSkillBlockReason.BattleSkillBlockMana, 0u),
                Is.EqualTo(UiText.Get(UiTextIds.UI_BATTLE_0312)));
            Assert.That(BattleSkillPanelLogic.BlockReasonText(eBattleSkillBlockReason.BattleSkillBlockCooldown, 2u),
                Is.EqualTo(UiText.Format(UiTextIds.UI_BATTLE_0311, 2u)));
            // 旧技能按 cooldown_id 分组共享冷却,本技能自己的键上可能没有回合数
            Assert.That(BattleSkillPanelLogic.BlockReasonText(eBattleSkillBlockReason.BattleSkillBlockCooldown, 0u),
                Is.EqualTo(UiText.Get(UiTextIds.UI_GUILD_0095)));
            Assert.That(BattleSkillPanelLogic.BlockReasonText(eBattleSkillBlockReason.BattleSkillBlockTrialVowNoControl, 0u),
                Is.EqualTo(UiText.Get(UiTextIds.UI_BATTLE_0306)));
            Assert.That(BattleSkillPanelLogic.BlockReasonText(eBattleSkillBlockReason.BattleSkillBlockDuelRuleNoControl, 0u),
                Is.EqualTo(UiText.Get(UiTextIds.UI_BATTLE_0519)));
            Assert.That(BattleSkillPanelLogic.BlockReasonText((eBattleSkillBlockReason)99, 0u),
                Is.EqualTo(UiText.Get(UiTextIds.UI_BATTLE_0521)));

            foreach (eBattleSkillBlockReason reason in Enum.GetValues(typeof(eBattleSkillBlockReason)))
            {
                if (reason == eBattleSkillBlockReason.BattleSkillBlockNone) continue;
                Assert.That(BattleSkillPanelLogic.BlockReasonText(reason, 1u), Is.Not.Empty, reason.ToString());
            }
        }

        [Test]
        public void IsRuleBan_OnlyForPrepBansAndNoControlRules()
        {
            Assert.That(BattleSkillPanelLogic.IsRuleBan(eBattleSkillBlockReason.BattleSkillBlockBanned), Is.True);
            Assert.That(BattleSkillPanelLogic.IsRuleBan(eBattleSkillBlockReason.BattleSkillBlockDuelRuleNoControl), Is.True);
            Assert.That(BattleSkillPanelLogic.IsRuleBan(eBattleSkillBlockReason.BattleSkillBlockTrialVowNoControl), Is.True);
            Assert.That(BattleSkillPanelLogic.IsRuleBan(eBattleSkillBlockReason.BattleSkillBlockMana), Is.False);
            Assert.That(BattleSkillPanelLogic.IsRuleBan(eBattleSkillBlockReason.BattleSkillBlockNone), Is.False);
        }

        [Test]
        public void ResolveCancelReturnLayer_ReturnsPreviousLayerPerActionOrigin()
        {
            Assert.That(BattleSkillPanelLogic.ResolveCancelReturnLayer(BattleCancelActionOrigin.Skill),
                Is.EqualTo(BattleCancelReturnLayer.SkillPanel));
            Assert.That(BattleSkillPanelLogic.ResolveCancelReturnLayer(BattleCancelActionOrigin.Item),
                Is.EqualTo(BattleCancelReturnLayer.ItemPanel));
            Assert.That(BattleSkillPanelLogic.ResolveCancelReturnLayer(BattleCancelActionOrigin.Attack),
                Is.EqualTo(BattleCancelReturnLayer.CommandRing));
            Assert.That(BattleSkillPanelLogic.ResolveCancelReturnLayer(BattleCancelActionOrigin.Capture),
                Is.EqualTo(BattleCancelReturnLayer.CommandRing));
            Assert.That(BattleSkillPanelLogic.ResolveCancelReturnLayer(BattleCancelActionOrigin.RecallPet),
                Is.EqualTo(BattleCancelReturnLayer.CommandRing));
            Assert.That(BattleSkillPanelLogic.ResolveCancelReturnLayer(BattleCancelActionOrigin.None),
                Is.EqualTo(BattleCancelReturnLayer.CommandRing));
        }

        [Test]
        public void ResolveTargetSide_MapsEnemyAllySelfMirrorAndUnknownAccurately()
        {
            Assert.That(BattleSkillPanelLogic.ResolveTargetSide(1101u, new SkillDefinition { targetTeam = "enemy" }),
                Is.EqualTo(BattleSkillDetailTargetSide.Enemy));
            Assert.That(BattleSkillPanelLogic.ResolveTargetSide(TurnPlan.MirrorCopySkillId, null),
                Is.EqualTo(BattleSkillDetailTargetSide.Enemy));
            Assert.That(BattleSkillPanelLogic.ResolveTargetSide(1301u, new SkillDefinition { targetTeam = "ally" }),
                Is.EqualTo(BattleSkillDetailTargetSide.Ally));
            Assert.That(BattleSkillPanelLogic.ResolveTargetSide(1103u, new SkillDefinition { targetTeam = "self" }),
                Is.EqualTo(BattleSkillDetailTargetSide.Ally));
            Assert.That(BattleSkillPanelLogic.ResolveTargetSide(1101u, null, new SkillTable { TargetTeam = 1u }),
                Is.EqualTo(BattleSkillDetailTargetSide.Enemy));
            Assert.That(BattleSkillPanelLogic.ResolveTargetSide(1301u, null, new SkillTable { TargetTeam = 2u }),
                Is.EqualTo(BattleSkillDetailTargetSide.Ally));
            Assert.That(BattleSkillPanelLogic.ResolveTargetSide(999999u, null),
                Is.EqualTo(BattleSkillDetailTargetSide.Both));
            Assert.That(BattleSkillPanelLogic.ResolveTargetSide(999999u, new SkillDefinition { targetTeam = "" }),
                Is.EqualTo(BattleSkillDetailTargetSide.Both));
        }

        [Test]
        public void BuildSkillDetail_FormatsActiveBlockedPassiveAndPetTargetsAccurately()
        {
            var player = new BattleActorState
            {
                ActorId = 1001UL,
                ActorType = eBattleActorType.BattleActorTypePlayer,
                MaxMana = 600UL,
            };
            var aoeDef = new SkillDefinition
            {
                id = 1102u,
                name = "横戈裂岳",
                type = "active",
                category = "attack",
                targetTeam = "enemy",
                maxTargets = 3u,
                manaPercent = 0.06,
                cooldownRounds = 1u,
                secondaryTargetPolicy = 4u,
                description = "对至多3名敌人造成物理伤害。",
            };
            var detail = BattleSkillPanelLogic.BuildSkillDetail(
                player, 1102u, aoeDef, null, isPassiveEntry: false,
                eBattleSkillBlockReason.BattleSkillBlockNone, isLastUsed: true, isSeasonal: false, inTargetMode: true);

            Assert.That(detail.Name, Is.EqualTo("横戈裂岳"));
            Assert.That(detail.IsCastable, Is.True);
            Assert.That(detail.IsLastUsed, Is.True);
            Assert.That(detail.StatusSeverity, Is.EqualTo(BattleSkillDetailStatusSeverity.Ready));
            Assert.That(detail.ManaCostValue, Does.Contain("36"));
            Assert.That(detail.CooldownValue, Is.EqualTo(UiText.Format(UiTextIds.UI_BATTLE_0272, 1u)));
            Assert.That(detail.TargetValue, Does.Contain("3"));
            Assert.That(detail.Description, Does.Contain("对至多3名敌人造成物理伤害。"));
            Assert.That(detail.Description, Does.Contain(UiText.Get(UiTextIds.UI_SKILLS_0046)));
            Assert.That(detail.ActionHint, Is.EqualTo(UiText.Format(UiTextIds.UI_BATTLE_0253, "横戈裂岳")));

            // 冷却中：显示剩余冷却且不可施放
            player.SkillCooldownRounds[1102u] = 2u;
            var cdDetail = BattleSkillPanelLogic.BuildSkillDetail(
                player, 1102u, aoeDef, null, isPassiveEntry: false,
                eBattleSkillBlockReason.BattleSkillBlockCooldown, isLastUsed: false, isSeasonal: true, inTargetMode: false);
            Assert.That(cdDetail.IsCastable, Is.False);
            Assert.That(cdDetail.StatusSeverity, Is.EqualTo(BattleSkillDetailStatusSeverity.Cooldown));
            Assert.That(cdDetail.CategoryBadge, Does.Contain(UiText.Get(UiTextIds.UI_SKILLS_0352)));
            Assert.That(cdDetail.CooldownValue, Does.Contain(UiText.Format(UiTextIds.UI_BATTLE_0311, 2u)));

            // 宠物配置技能使用 pet_max_targets 并提示三类合 1 招
            var pet = new BattleActorState
            {
                ActorId = 1003UL,
                ActorType = eBattleActorType.BattleActorTypePet,
                MaxMana = 200UL,
            };
            var tableRow = new SkillTable { Id = 1102u, BattleModel = 1u, MaxTargets = 5u, PetMaxTargets = 2u };
            var petDetail = BattleSkillPanelLogic.BuildSkillDetail(
                pet, 1102u, aoeDef, tableRow, isPassiveEntry: false,
                eBattleSkillBlockReason.BattleSkillBlockNone, isLastUsed: false, isSeasonal: false, inTargetMode: false);
            Assert.That(petDetail.TargetValue, Does.Contain("2"));
            Assert.That(petDetail.Description, Does.Contain(UiText.Get(UiTextIds.UI_BATTLE_0177)));

            // 被动技能：只读、无消耗、展示说明
            var passiveDef = new SkillDefinition
            {
                id = 13005u,
                name = "灵护诀",
                type = "passive",
                description = "开场获得护体灵盾。",
            };
            var passiveDetail = BattleSkillPanelLogic.BuildSkillDetail(
                player, 13005u, passiveDef, null, isPassiveEntry: true,
                eBattleSkillBlockReason.BattleSkillBlockNone, isLastUsed: false, isSeasonal: false, inTargetMode: false);
            Assert.That(passiveDetail.IsPassive, Is.True);
            Assert.That(passiveDetail.IsCastable, Is.False);
            Assert.That(passiveDetail.StatusSeverity, Is.EqualTo(BattleSkillDetailStatusSeverity.Passive));
            Assert.That(passiveDetail.ManaCostValue, Is.EqualTo(UiText.Get(UiTextIds.UI_PET_0167)));
            Assert.That(passiveDetail.Description, Does.Contain("开场获得护体灵盾。"));
        }

        [Test]
        public void SkillDetailArtBundle_HasValidLayoutSlicesMetaAndSafeNonOverlappingRects()
        {
            string bundleDir = Path.Combine(Directory.GetCurrentDirectory(), "Assets", "Resources", "UI", "Ugui", "Battle", "SkillDetail");
            string layoutPath = Path.Combine(bundleDir, "layout.json");
            Assert.That(File.Exists(layoutPath), Is.True, "Missing SkillDetail layout.json");
            Assert.That(File.Exists(layoutPath + ".meta"), Is.True, "Missing SkillDetail layout.json.meta");
            Assert.That(File.Exists(bundleDir + ".meta"), Is.True, "Missing SkillDetail folder .meta");

            string json = File.ReadAllText(layoutPath);
            Assert.That(json, Does.Contain("\"staticLockDiffMax\": 0"));

            string[] requiredSprites =
            {
                "shell_empty", "icon_slot", "pill_category", "pill_status_ready", "pill_status_blocked",
                "stat_chip", "scroll_track", "scroll_thumb", "btn_secondary", "btn_primary",
            };
            foreach (string key in requiredSprites)
            {
                string pngPath = Path.Combine(bundleDir, key + ".png");
                Assert.That(File.Exists(pngPath), Is.True, $"Missing sprite {key}.png");
                Assert.That(File.Exists(pngPath + ".meta"), Is.True, $"Missing sprite meta {key}.png.meta");

                var m = Regex.Match(json, $"\"{Regex.Escape(key)}\"\\s*:\\s*\\{{[^}}]*?\"sha256\"\\s*:\\s*\"([0-9a-f]{{64}})\"", RegexOptions.Singleline);
                Assert.That(m.Success, Is.True, $"Missing sha256 entry for {key} in layout.json");
                using var sha = SHA256.Create();
                string actualSha = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(pngPath))).Replace("-", string.Empty).ToLowerInvariant();
                Assert.That(actualSha, Is.EqualTo(m.Groups[1].Value), $"SHA-256 mismatch for {key}.png");
            }

            // 横屏选目标态与技能列表伴随态均在 2560×1080 设计面内，且不压底部确认取消条、技能列表、命令环与角色卡
            var design = new Rect(0f, 0f, 2560f, 1080f);
            Assert.That(BattleUiLayout.Contains(design, BattleSkillDetailCard.LandscapeEnemyTargetRect), Is.True);
            Assert.That(BattleUiLayout.Contains(design, BattleSkillDetailCard.LandscapeAllyTargetRect), Is.True);
            Assert.That(BattleUiLayout.Contains(design, BattleSkillDetailCard.LandscapePanelDockRect), Is.True);

            // 含顶匾上探（-20px）的完整视觉外框亦不得遮挡任意敌/我可选目标或底栏/侧栏控件
            Rect WithPlaqueMargin(Rect r) => new Rect(r.x, r.y - 20f, r.width, r.height + 20f);
            Rect enemyTargetCard = WithPlaqueMargin(BattleSkillDetailCard.LandscapeEnemyTargetRect);
            Rect allyTargetCard = WithPlaqueMargin(BattleSkillDetailCard.LandscapeAllyTargetRect);

            var commandRingRect = new Rect(
                BattleCommandRing.CenterX - BattleCommandRing.RingSize * 0.5f,
                BattleCommandRing.CenterY - BattleCommandRing.RingSize * 0.5f,
                BattleCommandRing.RingSize, BattleCommandRing.RingSize);
            var partyCardsRect = new Rect(2190f, 0f, 370f, 512f);
            var quickParryRect = new Rect(1660f, 926f, 320f, 54f);
            var pingBarRect = new Rect(40f, 868f, 420f, 84f);

            foreach (var card in new[] { enemyTargetCard, allyTargetCard })
            {
                Assert.That(card.Overlaps(BattleScreen.ConfirmRect), Is.False);
                Assert.That(card.Overlaps(BattleScreen.CancelRect), Is.False);
                Assert.That(card.Overlaps(BattleScreen.TargetHintRect), Is.False);
                Assert.That(card.Overlaps(BattleScreen.HintRect), Is.False);
                Assert.That(card.Overlaps(commandRingRect), Is.False);
                Assert.That(card.Overlaps(partyCardsRect), Is.False);
                Assert.That(card.Overlaps(quickParryRect), Is.False);
                Assert.That(card.Overlaps(BattleScreen.SurrenderButtonRect), Is.False);
                Assert.That(card.Overlaps(BattleScreen.SummonButtonRect), Is.False);
                Assert.That(card.Overlaps(pingBarRect), Is.False);
            }
            Assert.That(BattleSkillDetailCard.LandscapePanelDockRect.Overlaps(new Rect(830f, 380f, 900f, 400f)), Is.False);

            // 回归防线：读取正式 BattleFormationLayout.asset 实测敌我 10 槽 + 前排宠物位，严禁详情卡遮挡任意可选目标
            AssertTargetCardsClearFormationAsset(enemyTargetCard, allyTargetCard);

            // 竖屏位置在 1080×1920 设计面内，列表伴随态不压技能面板，选目标态零遮挡对应阵营全部 10 槽 + 宠物位
            var portraitDesign = new Rect(0f, 0f, BattlePortraitProfile.DesignWidth, BattlePortraitProfile.DesignHeight);
            Assert.That(BattleUiLayout.Contains(portraitDesign, BattlePortraitProfile.SkillDetailPanelDockRect), Is.True);
            Assert.That(BattleUiLayout.Contains(portraitDesign, BattlePortraitProfile.SkillDetailEnemyTargetRect), Is.True);
            Assert.That(BattleUiLayout.Contains(portraitDesign, BattlePortraitProfile.SkillDetailAllyTargetRect), Is.True);
            Assert.That(BattlePortraitProfile.SkillDetailPanelDockRect.Overlaps(BattlePortraitProfile.SkillPanelRect), Is.False);
            AssertPortraitTargetCardsClearUnits();
        }

        private static void AssertTargetCardsClearFormationAsset(Rect enemyTargetCard, Rect allyTargetCard)
        {
            string assetPath = Path.Combine(Directory.GetCurrentDirectory(), "Assets", "Resources", "Battle", "BattleFormationLayout.asset");
            Assert.That(File.Exists(assetPath), Is.True, "Missing BattleFormationLayout.asset");
            string yaml = File.ReadAllText(assetPath);

            var enemySection = Regex.Match(yaml, @"enemy:\s*(.*?)\s*ally:", RegexOptions.Singleline);
            var allySection = Regex.Match(yaml, @"ally:\s*(.*?)\s*enemyVerticalOffsetPixels:", RegexOptions.Singleline);
            var offsetMatch = Regex.Match(yaml, @"enemyVerticalOffsetPixels:\s*(-?\d+(?:\.\d+)?)");
            Assert.That(enemySection.Success && allySection.Success && offsetMatch.Success, Is.True, "Unexpected BattleFormationLayout.asset YAML");

            float enemyOffsetY = float.Parse(offsetMatch.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            var enemyPoints = ParseYamlVec2List(enemySection.Groups[1].Value);
            var allyPoints = ParseYamlVec2List(allySection.Groups[1].Value);
            Assert.That(enemyPoints.Count, Is.EqualTo(BattleStage.SlotsPerTeam));
            Assert.That(allyPoints.Count, Is.EqualTo(BattleStage.SlotsPerTeam));

            static Rect LandscapeUnitBounds(Vector2 foot, float depthY)
            {
                float s = 1f - (BattleStage.DepthScaleReferenceY - depthY) * BattleStage.DepthScalePerPixel;
                return new Rect(foot.x - 110f * s, foot.y - BattleUnitView.OverheadReach * s, 220f * s, (BattleUnitView.OverheadReach + 40f) * s);
            }

            for (int i = 0; i < BattleStage.SlotsPerTeam; i++)
            {
                var eFoot = enemyPoints[i] + new Vector2(0f, enemyOffsetY);
                Assert.That(enemyTargetCard.Overlaps(LandscapeUnitBounds(eFoot, enemyPoints[i].y)), Is.False,
                    $"LandscapeEnemyTargetRect overlaps enemy slot {i} at {eFoot}");
                if (i < BattleStage.FrontRowCount)
                {
                    var ePet = eFoot + new Vector2(35f, 8f);
                    Assert.That(enemyTargetCard.Overlaps(LandscapeUnitBounds(ePet, enemyPoints[i].y)), Is.False,
                        $"LandscapeEnemyTargetRect overlaps enemy pet slot {i} at {ePet}");
                }

                var aFoot = allyPoints[i];
                Assert.That(allyTargetCard.Overlaps(LandscapeUnitBounds(aFoot, allyPoints[i].y)), Is.False,
                    $"LandscapeAllyTargetRect overlaps ally slot {i} at {aFoot}");
                if (i < BattleStage.FrontRowCount)
                {
                    var aPet = aFoot + new Vector2(-30f, -25f);
                    Assert.That(allyTargetCard.Overlaps(LandscapeUnitBounds(aPet, allyPoints[i].y)), Is.False,
                        $"LandscapeAllyTargetRect overlaps ally pet slot {i} at {aPet}");
                }
            }
        }

        private static void AssertPortraitTargetCardsClearUnits()
        {
            static Rect PortraitUnitHitAndName(Vector2 foot)
            {
                float s = BattlePortraitProfile.DepthScale(foot.y);
                return new Rect(foot.x - 110f * s, foot.y - 240f * s, 220f * s, 280f * s);
            }

            // 检验默认态（安全区=0）与极端刘海/胶囊/底部指示条（76px）两种安全边距下的零遮挡
            foreach (float inset in new[] { 0f, 76f })
            {
                var enemyCard = new Rect(
                    BattlePortraitProfile.SkillDetailEnemyTargetRect.x,
                    Mathf.Max(720f, BattlePortraitProfile.SkillDetailEnemyTargetRect.y - inset),
                    BattlePortraitProfile.SkillDetailEnemyTargetRect.width,
                    BattlePortraitProfile.SkillDetailEnemyTargetRect.height);
                var allyCard = new Rect(
                    BattlePortraitProfile.SkillDetailAllyTargetRect.x,
                    Mathf.Min(BattlePortraitProfile.SkillDetailAllyTargetRect.y + inset, 736f - BattlePortraitProfile.SkillDetailAllyTargetRect.height),
                    BattlePortraitProfile.SkillDetailAllyTargetRect.width,
                    BattlePortraitProfile.SkillDetailAllyTargetRect.height);

                for (int i = 0; i < BattleStage.SlotsPerTeam; i++)
                {
                    var (eFoot, _) = BattlePortraitProfile.GetSlotPlacement(false, i);
                    Assert.That(enemyCard.Overlaps(PortraitUnitHitAndName(eFoot)), Is.False,
                        $"Portrait enemy target card overlaps enemy slot {i} (inset={inset})");
                    if (i < BattleStage.FrontRowCount)
                    {
                        var ePet = eFoot + BattlePortraitProfile.PetReserveOffset(false);
                        Assert.That(enemyCard.Overlaps(PortraitUnitHitAndName(ePet)), Is.False,
                            $"Portrait enemy target card overlaps enemy pet slot {i} (inset={inset})");
                    }

                    var (aFoot, _) = BattlePortraitProfile.GetSlotPlacement(true, i);
                    Assert.That(allyCard.Overlaps(PortraitUnitHitAndName(aFoot)), Is.False,
                        $"Portrait ally target card overlaps ally slot {i} (inset={inset})");
                    if (i < BattleStage.FrontRowCount)
                    {
                        var aPet = aFoot + BattlePortraitProfile.PetReserveOffset(true);
                        Assert.That(allyCard.Overlaps(PortraitUnitHitAndName(aPet)), Is.False,
                            $"Portrait ally target card overlaps ally pet slot {i} (inset={inset})");
                    }
                }
            }
        }

        private static List<Vector2> ParseYamlVec2List(string block)
        {
            var result = new List<Vector2>();
            foreach (System.Text.RegularExpressions.Match m in Regex.Matches(block, @"\{\s*x:\s*(-?\d+(?:\.\d+)?)\s*,\s*y:\s*(-?\d+(?:\.\d+)?)\s*\}"))
            {
                result.Add(new Vector2(
                    float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                    float.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)));
            }
            return result;
        }
    }
}
