using System.IO;
using MmorpgClient.UI.Ugui;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace MmorpgClient.UI.EditorTools
{
    public static class QdaoTypographyFontImport
    {
        public const string BodyAssetPath = "Assets/Resources/Fonts/QdaoBody SDF.asset";
        public const string PrimaryAssetPath = "Assets/Resources/Fonts/LXGWWenKaiLite SDF.asset";
        public const string PrimarySourcePath = "Assets/Resources/Fonts/LXGWWenKaiLite-Medium.ttf";

        [MenuItem("MMORPG/UI/Ensure calligraphic primary font")]
        public static void EnsurePrimaryFontAsset()
        {
            if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(PrimaryAssetPath) != null) return;
            var source = AssetDatabase.LoadAssetAtPath<Font>(PrimarySourcePath);
            if (source == null) throw new FileNotFoundException("Bundled LXGW WenKai font is missing.", PrimarySourcePath);
            var font = TMP_FontAsset.CreateFontAsset(source, 72, 8, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                2048, 2048, AtlasPopulationMode.Dynamic, true);
            font.name = "LXGWWenKaiLite SDF";
            font.isMultiAtlasTexturesEnabled = true;
            font.TryAddCharacters("宝宝培养属性加点技能条目点我的灵狐普通变异灵兽神兽圣兽灵阶突破五阶徽章更多培养出战休息帮会成员排行商店活动任务等级职业性别服务器气血法力物理伤害法术治疗效果护盾容量封主动命中修习一次十次刷新保存分配恢复当前清零详情主动攻击障碍辅助被动银两不足冷却回合持续消耗目标类别主要效果0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz，。！？：、（）·+-/%—");
            AssetDatabase.CreateAsset(font, PrimaryAssetPath);
            font.material.name = "LXGWWenKaiLite SDF Material";
            AssetDatabase.AddObjectToAsset(font.material, font);
            foreach (var atlas in font.atlasTextures)
                if (atlas != null && !AssetDatabase.Contains(atlas))
                {
                    atlas.name = "LXGWWenKaiLite SDF Atlas";
                    AssetDatabase.AddObjectToAsset(atlas, font);
                }
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssets();
            QdaoUguiTheme.ResetRuntimeCaches();
        }

        [MenuItem("MMORPG/UI/Ensure readable Chinese body font")]
        public static void EnsureBodyFontAsset()
        {
            if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyAssetPath) != null) return;
            var source = AssetDatabase.LoadAssetAtPath<Font>("Assets/Resources/Fonts/TeamNotoSansSC.otf");
            if (source == null) throw new FileNotFoundException("Bundled Chinese font is missing.");
            var font = QdaoUguiTypography.CreateBodyFont(source);
            // Prewarm common controls; player names and server content use the dynamic atlas.
            font.TryAddCharacters("账号密码登录取消确认返回创建角色帮会成员排行商店活动任务等级职业性别服务器请输入道友天地五行金木水火土男女0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz，。！？：、（）·+-/%");
            AssetDatabase.CreateAsset(font, BodyAssetPath);
            font.material.name = "QdaoBody SDF Material";
            AssetDatabase.AddObjectToAsset(font.material, font);
            foreach (var atlas in font.atlasTextures)
                if (atlas != null && !AssetDatabase.Contains(atlas))
                {
                    atlas.name = "QdaoBody SDF Atlas";
                    AssetDatabase.AddObjectToAsset(atlas, font);
                }
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssets();
            QdaoUguiTypography.ResetRuntimeCache();
        }
    }
}
