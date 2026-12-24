using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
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
        private const string UiTextIdsPath = "Assets/Scripts/Localization/Generated/UiTextIds.cs";

        [MenuItem("MMORPG/UI/Ensure calligraphic primary font")]
        public static void EnsurePrimaryFontAsset()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(PrimaryAssetPath);
            if (font == null)
            {
                var source = AssetDatabase.LoadAssetAtPath<Font>(PrimarySourcePath);
                if (source == null) throw new FileNotFoundException("Bundled LXGW WenKai font is missing.", PrimarySourcePath);
                font = TMP_FontAsset.CreateFontAsset(source, 64, 7, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                    2048, 2048, AtlasPopulationMode.Dynamic, true);
                font.name = "LXGWWenKaiLite SDF";
                font.isMultiAtlasTexturesEnabled = true;
                AssetDatabase.CreateAsset(font, PrimaryAssetPath);
                font.material.name = "LXGWWenKaiLite SDF Material";
                AssetDatabase.AddObjectToAsset(font.material, font);
            }

            font.TryAddCharacters(CollectPrewarmCharacters());
            foreach (var atlas in font.atlasTextures)
            {
                if (atlas != null && !AssetDatabase.Contains(atlas))
                {
                    atlas.name = "LXGWWenKaiLite SDF Atlas";
                    AssetDatabase.AddObjectToAsset(atlas, font);
                }
            }
            EditorUtility.SetDirty(font);
            BindTmpDefaultFont(font);
            AssetDatabase.SaveAssets();
            QdaoUguiTheme.ResetRuntimeCaches();
        }

        private static string CollectPrewarmCharacters()
        {
            var chars = new HashSet<char>("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz，。！？：、（）·+-/%—✕✓√");
            if (File.Exists(UiTextIdsPath))
            {
                string src = File.ReadAllText(UiTextIdsPath, Encoding.UTF8);
                foreach (System.Text.RegularExpressions.Match m in Regex.Matches(src, @"<summary>([^<]+)</summary>"))
                {
                    string val = m.Groups[1].Value;
                    for (int i = 0; i < val.Length; ++i)
                    {
                        char c = val[i];
                        if (!char.IsControl(c)) chars.Add(c);
                    }
                }
            }
            var sb = new StringBuilder(chars.Count);
            foreach (char c in chars) sb.Append(c);
            return sb.ToString();
        }

        private static void BindTmpDefaultFont(TMP_FontAsset primary)
        {
            if (primary == null) return;
            var settings = TMP_Settings.instance;
            if (settings == null) return;
            var so = new SerializedObject(settings);
            var prop = so.FindProperty("m_defaultFontAsset");
            if (prop != null && prop.objectReferenceValue != primary)
            {
                prop.objectReferenceValue = primary;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(settings);
            }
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
                    atlas.hideFlags = HideFlags.None;
                    atlas.name = "QdaoBody SDF Atlas";
                    AssetDatabase.AddObjectToAsset(atlas, font);
                }
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssets();
            QdaoUguiTypography.ResetRuntimeCache();
        }
    }
}
