using System;
using System.Linq;
using MmorpgClient.UI.Ugui.Guild;
using MmorpgClient.UI.Ugui.Skills;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using MmorpgClient.Localization;

namespace MmorpgClient.UI.Ugui.Pet
{
    public sealed partial class PetCultivationPanel
    {
        private Button _skillUpgrade, _skillUpgradeTen;

        private void BuildSkills(float x, float width)
        {
            Label("PetSkillsTitle", _body, x + 16f, 172f, width - 178f, 40f, UiText.Get(UiTextIds.UI_PET_0156), 32f, Green, role: QdaoUiTypographyRole.Heading);
            var state = SkillState;
            bool hasAuthority = state?.IsConnected == true && !state.IsReadOnly && state.Snapshot != null;
            var refresh = ActionButton("PetSkillsRefresh", _body, x + width - 132f, 170f, 132f, 42f, UiText.Get(UiTextIds.UI_BATTLE_0456), false,
                RefreshSkills, null, 22f);
            refresh.interactable = _client?.IsReady == true && Selected != null && state?.IsLoading != true && state?.IsBusy != true;

            bool hasPassive = hasAuthority && state.Snapshot.Entries.Any(e => e?.Definition?.IsPassive == true);
            string[] categories = hasPassive ? new[] { UiText.Get(UiTextIds.UI_PET_0157), UiText.Get(UiTextIds.UI_BATTLE_0176), UiText.Get(UiTextIds.GAME_BATTLE_0167), UiText.Get(UiTextIds.UI_ATTRIBUTE_0065) } : new[] { UiText.Get(UiTextIds.UI_PET_0157), UiText.Get(UiTextIds.UI_BATTLE_0176), UiText.Get(UiTextIds.GAME_BATTLE_0167) };
            if (_skillCategory >= categories.Length) _skillCategory = 0;
            BuildInlineFilterBar("PetSkillFilter", x, 224f, width, categories, _skillCategory, idx => { _skillCategory = idx; Render(); });

            float listX = x, listW = Mathf.Floor((width - 20f) * .44f), detailX = listX + listW + 20f, detailW = width - listW - 20f;
            const float bodyY = 268f;
            const float bodyH = 396f;
            Scroll("PetSkillList", _body, listX, bodyY, listW, bodyH, out var list);
            var entries = hasAuthority ? state.Snapshot.Entries.Where(e => e?.Definition != null && SkillCategory(e.Definition) == _skillCategory).ToArray()
                : new SkillEntryState[0];
            var selected = entries.FirstOrDefault(e => e.Id == _selectedSkillId) ?? entries.FirstOrDefault();
            if (selected != null) _selectedSkillId = selected.Id;
            list.sizeDelta = new Vector2(listW, Mathf.Max(bodyH, entries.Length * 78f));
            for (int i = 0; i < entries.Length; ++i)
            {
                var entry = entries[i];
                bool isSelected = selected == entry;
                var button = ActionButton("PetSkill" + entry.Id, list, 0f, i * 78f, listW, 72f, "", isSelected,
                    () => { _selectedSkillId = entry.Id; Render(); }, isSelected ? "pet_card_selected" : "mail_row_normal");
                var parent = (RectTransform)button.transform;
                CreateCircularMedallion(parent, "PetSkillIcon" + entry.Id, 10f, 8f, 56f,
                    CharacterPetArt.Skill(entry.Id, 64) ?? CharacterPetArt.Get("round_badge_taiji"));
                // pet_card_selected（guild_row_self）为浅玉绿纸底，用深玉墨绿保高对比度与帮会原图一致
                Label("PetSkillName" + entry.Id, parent, 78f, 6f, listW - 92f, 34f, entry.Definition.name, 26f,
                    isSelected ? Green : RichInk, role: QdaoUiTypographyRole.Heading);
                Label("PetSkillSummary" + entry.Id, parent, 78f, 40f, listW - 92f, 26f,
                    entry.Definition.KindLabel + " · " + (entry.Rank > 0 ? UiText.Format(UiTextIds.UI_ATTRIBUTE_0051, entry.Rank) : UiText.Get(UiTextIds.UI_ATTRIBUTE_0091)), 19f,
                    isSelected ? SelectedInk : Muted);
                GuildUiArt.Line(parent, "PetSkillRule" + entry.Id, 4f, 70f, listW - 8f);
            }
            if (entries.Length == 0)
                Label("PetSkillEmpty", list, 16f, 120f, listW - 32f, 120f,
                    Selected == null ? UiText.Get(UiTextIds.UI_PET_0087) : state?.IsLoading == true ? UiText.Get(UiTextIds.UI_PET_0158) :
                    !string.IsNullOrEmpty(state?.Error) ? state.Error : !hasAuthority ? UiText.Get(UiTextIds.UI_PET_0159) : UiText.Get(UiTextIds.UI_PET_0160),
                    23f, Muted, TextAlignmentOptions.Center, wrap: true);

            Art("PetSkillDetailPanel", _body, detailX, bodyY, detailW, bodyH, "guild_announcement");
            if (selected != null) BuildSkillDetail(selected, state, detailX, detailW, bodyY, bodyH);
            else Label("PetSkillDetailEmpty", _body, detailX + 24f, bodyY + 120f, detailW - 48f, 120f,
                hasAuthority ? UiText.Get(UiTextIds.UI_PET_0161) : UiText.Get(UiTextIds.UI_PET_0162), 25f, Muted, TextAlignmentOptions.Center, wrap: true);

            Label("PetSkillTurnRule", _body, x + 4f, 710f, 360f, 36f, UiText.Get(UiTextIds.UI_PET_0163), 19f, Muted);
            if (state != null) _message = state.Error ?? state.Message;
        }

        private void BuildSkillDetail(SkillEntryState entry, SkillBookViewState state, float x, float width, float topY, float panelH)
        {
            var definition = entry.Definition;
            CreateCircularMedallion(_body, "PetSelectedSkillIcon", x + 22f, topY + 18f, 88f,
                CharacterPetArt.Skill(entry.Id, 128) ?? CharacterPetArt.Get("round_badge_taiji"));
            Label("PetSelectedSkillName", _body, x + 124f, topY + 20f, width - 146f, 46f, definition.name, 33f, Green, role: QdaoUiTypographyRole.Heading);
            Label("PetSelectedSkillKind", _body, x + 124f, topY + 68f, width - 146f, 32f, UiText.Format(UiTextIds.UI_PET_0263, definition.KindLabel), 21f, Muted);
            GuildUiArt.Line(_body, "PetSkillDetailHeaderRule", x + 22f, topY + 116f, width - 44f);

            float scrollY = topY + 126f;
            float scrollH = panelH - 186f;
            Scroll("PetSkillDetail", _body, x + 24f, scrollY, width - 48f, scrollH, out var content);
            float textWidth = width - 48f;
            string category = string.Equals(definition.CategoryLabel, definition.KindLabel, StringComparison.Ordinal)
                ? definition.KindLabel
                : definition.KindLabel + " · " + definition.CategoryLabel;
            Label("PetSkillCategory", content, 0f, 0f, textWidth, 34f, UiText.Get(UiTextIds.UI_PET_0164) + category, 22f, Ink);
            string descText = UiText.Get(UiTextIds.UI_PET_0165) + (string.IsNullOrEmpty(definition.description) ? "—" : definition.description);
            var description = Label("PetSkillDescription", content, 0f, 40f, textWidth, 120f, descText, 22f, Ink,
                TextAlignmentOptions.TopLeft, wrap: true);
            description.ForceMeshUpdate();
            float descriptionHeight = Mathf.Max(38f, description.GetPreferredValues(descText, textWidth, float.PositiveInfinity).y + 8f);
            description.rectTransform.sizeDelta = new Vector2(textWidth, descriptionHeight);
            float y = 40f + descriptionHeight + 10f;
            string targets = definition.TargetLabel == "—" || (!definition.IsPassive && definition.targetTeam != "self" && definition.maxTargets == 0) ? "—" :
                definition.IsPassive || definition.targetTeam == "self" ? definition.TargetLabel : UiText.Format(UiTextIds.UI_ATTRIBUTE_0079, definition.TargetLabel, definition.maxTargets);
            Label("PetSkillTargets", content, 0f, y, textWidth, 34f, UiText.Get(UiTextIds.UI_PET_0166) + targets, 22f, Ink);
            y += 42f;
            string mana = definition.IsPassive ? UiText.Get(UiTextIds.UI_PET_0167) : UiText.Format(UiTextIds.UI_PET_0168,definition.manaPercent * 100);
            Label("PetSkillParameters", content, 0f, y, textWidth, 68f,
                UiText.Format(UiTextIds.UI_PET_0169,entry.Rank,entry.RankLimit,mana,definition.cooldownRounds,(definition.durationRounds == 0 ? "—" : definition.durationRounds + UiText.Get(UiTextIds.UI_ATTRIBUTE_0069))),
                21f, Ink, TextAlignmentOptions.TopLeft, wrap: true);
            content.sizeDelta = new Vector2(textWidth, y + 76f);

            GuildUiArt.Line(_body, "PetSkillDetailFooterRule", x + 22f, topY + panelH - 54f, width - 44f);
            string condition = entry.LockedReason;
            if (string.IsNullOrEmpty(condition)) condition = entry.Rank >= entry.RankLimit ? UiText.Get(UiTextIds.UI_PET_0170) :
                UiText.Format(UiTextIds.UI_PET_0171,entry.NextRankCost,state.Snapshot.CurrencyBalance);
            Label("PetSkillLearnCondition", _body, x + 24f, topY + panelH - 46f, width - 48f, 36f, condition, 19f, Muted);

            _skillUpgrade = ActionButton("PetSkillUpgrade", _body, RightColX + RightColWidth - 472f, FooterPrimaryY, 250f, FooterPrimaryHeight, UiText.Get(UiTextIds.UI_PET_0172), true,
                () => UpgradeSelected(1), null, 27f);
            _skillUpgradeTen = ActionButton("PetSkillUpgradeTen", _body, RightColX + RightColWidth - 208f, FooterSecondaryY, 208f, FooterSecondaryHeight, UiText.Get(UiTextIds.UI_PET_0173), false,
                () => UpgradeSelected(10), null, 24f);
            bool canUpgrade = !BattleLocked && SkillBookViewState.CanUpgrade(state, entry);
            _skillUpgrade.interactable = _skillUpgradeTen.interactable = canUpgrade;
            SyncSaveButtonStyle(_skillUpgrade, canUpgrade);
        }

        private void UpgradeSelected(uint count)
        {
            var state = SkillState;
            var entry = state?.Snapshot?.Find(_selectedSkillId);
            if (BattleLocked || !SkillBookViewState.CanUpgrade(state, entry)) return;
            _skills.Upgrade(Context, entry.Id, entry.Rank, count);
        }

        private static int SkillCategory(SkillDefinition definition) => definition.IsPassive ? 3 : definition.IsObstacle ? 1 : definition.IsSupport ? 2 : 0;
    }
}
