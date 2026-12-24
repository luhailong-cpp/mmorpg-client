using MmorpgClient.UI.Ugui;
using UnityEngine;

/// <summary>人物和宝宝窗口共用控件与技能画芯：通用窗框/卡片/按钮优先映射至 650 KB 公共 TeamStyleCommon V2 图集。</summary>
public static class CharacterPetArt
{
    private const string Folder = "UI/Ugui/CharacterPet/";
    private const string TeamCommon = "UI/Ugui/TeamStyleCommon/";
    private static Font _font;
    public static Font Font => _font != null
        ? _font
        : (_font = Resources.Load<Font>(QdaoUguiTheme.PrimaryFontPath) ?? Resources.Load<Font>("Fonts/SimKai"));

    public static Sprite Get(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        string teamKey = key switch
        {
            "window_frame" => "win_frame_9slice",
            "title_plate" => "win_title_plaque",
            "close-jade" => "win_close_btn",
            "close_button" => "win_close_btn",
            "application_card" => "win_card_9slice",
            "mail_row_normal" => "win_card_9slice",
            "pet_card_selected" => "win_card_selected_9slice",
            "section_plate" => "win_section_header",
            "button_primary" => "win_btn_primary",
            "mail_tab_selected" => "win_btn_primary",
            "button_secondary" => "win_btn_secondary",
            "mail_tab_normal" => "win_btn_secondary",
            _ => null,
        };
        if (teamKey != null)
        {
            var shared = QdaoUguiTheme.TryLoadSprite(TeamCommon + teamKey);
            if (shared != null) return shared;
        }
        return Resources.Load<Sprite>(Folder + "Controls/" + key);
    }

    public static Sprite Skill(uint tableId, int size = 128)
    {
        var key = SkillPath(tableId, size);
        return key == null ? null : Resources.Load<Sprite>(key);
    }

    public static string SkillPath(uint tableId, int size = 128)
    {
        string id = CharacterPetIconIds.Find(tableId);
        return id == null ? null : Folder + "Icons/" + (size <= 64 ? 64 : size <= 128 ? 128 : 256) + "/" + id;
    }
}
