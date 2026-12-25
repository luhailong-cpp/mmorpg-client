using System;
using System.Globalization;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Share
{
    /// <summary>分享直达意图类型（同时覆盖小游戏 query 参数与世界/私聊/剪贴板口令）。</summary>
    public enum DeepLinkShareKind : byte
    {
        None = 0,
        TrialChallengeCard = 1,
        BattleReport = 2,
        OpenDuelInvite = 3,
    }

    /// <summary>结构化分享直达意图（纯值类型，零 UnityEngine 依赖）。</summary>
    public readonly struct DeepLinkShareIntent : IEquatable<DeepLinkShareIntent>
    {
        public DeepLinkShareKind Kind { get; }
        public ulong TargetId { get; }
        public bool IsValid => Kind != DeepLinkShareKind.None && TargetId != 0UL;

        public DeepLinkShareIntent(DeepLinkShareKind kind, ulong targetId)
        {
            Kind = targetId != 0UL ? kind : DeepLinkShareKind.None;
            TargetId = kind != DeepLinkShareKind.None ? targetId : 0UL;
        }

        public string ToQueryString() => IsValid ? MiniGameDeepLinkModels.BuildQueryString(Kind, TargetId) : string.Empty;
        public string ToChatToken() => IsValid ? MiniGameDeepLinkModels.BuildChatToken(Kind, TargetId) : string.Empty;

        public bool Equals(DeepLinkShareIntent other) => Kind == other.Kind && TargetId == other.TargetId;
        public override bool Equals(object obj) => obj is DeepLinkShareIntent other && Equals(other);
        public override int GetHashCode() => unchecked(((int)Kind * 397) ^ TargetId.GetHashCode());
    }

    /// <summary>
    /// 微信/抖音小游戏分享 query 解析与游戏内口令（#TJC: / #BR: / #DUEL:）纯 C# 模型。
    /// 全部对外分享标题均取自多语言表合规文案，零物质奖励诱导、零外链/捐赠词。
    /// </summary>
    public static class MiniGameDeepLinkModels
    {
        public const string TrialCardTokenPrefix = "#TJC:";
        public const string BattleReportTokenPrefix = "#BR:";
        public const string OpenDuelTokenPrefix = "#DUEL:";
        public const string TokenSuffix = "#";

        public const string QueryShareKey = "share";
        public const string QueryIdKey = "id";
        public const string ShareValueTrialCard = "tjc";
        public const string ShareValueBattleReport = "br";
        public const string ShareValueOpenDuel = "duel";

        public static string BuildQueryString(DeepLinkShareKind kind, ulong targetId)
        {
            if (targetId == 0UL) return string.Empty;
            string code = kind switch
            {
                DeepLinkShareKind.TrialChallengeCard => ShareValueTrialCard,
                DeepLinkShareKind.BattleReport => ShareValueBattleReport,
                DeepLinkShareKind.OpenDuelInvite => ShareValueOpenDuel,
                _ => null,
            };
            if (string.IsNullOrEmpty(code)) return string.Empty;
            return QueryShareKey + "=" + code + "&" + QueryIdKey + "=" + targetId.ToString(CultureInfo.InvariantCulture);
        }

        public static string BuildChatToken(DeepLinkShareKind kind, ulong targetId)
        {
            if (targetId == 0UL) return string.Empty;
            string prefix = kind switch
            {
                DeepLinkShareKind.TrialChallengeCard => TrialCardTokenPrefix,
                DeepLinkShareKind.BattleReport => BattleReportTokenPrefix,
                DeepLinkShareKind.OpenDuelInvite => OpenDuelTokenPrefix,
                _ => null,
            };
            if (string.IsNullOrEmpty(prefix)) return string.Empty;
            return prefix + targetId.ToString(CultureInfo.InvariantCulture) + TokenSuffix;
        }

        /// <summary>解析小游戏冷/热启动 query（例如 "share=br&amp;id=9001" 或完整 URL "?share=duel&amp;id=501"）。</summary>
        public static bool TryParseQuery(string rawQueryOrUrl, out DeepLinkShareIntent intent)
        {
            intent = default;
            if (string.IsNullOrWhiteSpace(rawQueryOrUrl)) return false;

            string query = rawQueryOrUrl.Trim();
            int qMark = query.IndexOf('?');
            if (qMark >= 0)
                query = qMark + 1 < query.Length ? query.Substring(qMark + 1) : string.Empty;
            int hashIdx = query.IndexOf('#');
            if (hashIdx >= 0)
                query = query.Substring(0, hashIdx);
            query = Uri.UnescapeDataString(query.Replace('+', ' ')).Trim();
            if (query.Length == 0) return false;

            string shareType = null;
            ulong parsedId = 0UL;

            string[] pairs = query.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                string pair = pairs[i];
                if (string.IsNullOrWhiteSpace(pair)) continue;
                int eq = pair.IndexOf('=');
                if (eq <= 0 || eq + 1 >= pair.Length) continue;
                string key = pair.Substring(0, eq).Trim().ToLowerInvariant();
                string val = pair.Substring(eq + 1).Trim();
                if (key == QueryShareKey)
                {
                    shareType = val.ToLowerInvariant();
                }
                else if (key == QueryIdKey)
                {
                    ulong.TryParse(val, NumberStyles.None, CultureInfo.InvariantCulture, out parsedId);
                }
                else if (key == ShareValueTrialCard || key == ShareValueBattleReport || key == ShareValueOpenDuel)
                {
                    if (ulong.TryParse(val, NumberStyles.None, CultureInfo.InvariantCulture, out ulong directId) && directId != 0UL)
                    {
                        shareType = key;
                        parsedId = directId;
                    }
                }
            }

            if (parsedId == 0UL || string.IsNullOrEmpty(shareType)) return false;
            DeepLinkShareKind kind = shareType switch
            {
                ShareValueTrialCard => DeepLinkShareKind.TrialChallengeCard,
                ShareValueBattleReport => DeepLinkShareKind.BattleReport,
                ShareValueOpenDuel => DeepLinkShareKind.OpenDuelInvite,
                _ => DeepLinkShareKind.None,
            };
            if (kind == DeepLinkShareKind.None) return false;
            intent = new DeepLinkShareIntent(kind, parsedId);
            return true;
        }

        /// <summary>从聊天消息或剪贴板文本中解析 #TJC:id#、#BR:id# 或 #DUEL:id# 口令。</summary>
        public static bool TryParseToken(string text, out DeepLinkShareIntent intent)
        {
            intent = default;
            if (string.IsNullOrEmpty(text)) return false;
            if (TryExtractTagId(text, TrialCardTokenPrefix, out ulong tjcId))
            {
                intent = new DeepLinkShareIntent(DeepLinkShareKind.TrialChallengeCard, tjcId);
                return true;
            }
            if (TryExtractTagId(text, BattleReportTokenPrefix, out ulong brId))
            {
                intent = new DeepLinkShareIntent(DeepLinkShareKind.BattleReport, brId);
                return true;
            }
            if (TryExtractTagId(text, OpenDuelTokenPrefix, out ulong duelId))
            {
                intent = new DeepLinkShareIntent(DeepLinkShareKind.OpenDuelInvite, duelId);
                return true;
            }
            return false;
        }

        public static bool TryParseBattleReportShareId(string text, out ulong shareId)
            => TryExtractTagId(text, BattleReportTokenPrefix, out shareId);

        public static bool TryParseOpenDuelChallengeId(string text, out ulong challengeId)
            => TryExtractTagId(text, OpenDuelTokenPrefix, out challengeId);

        /// <summary>统一解析剪贴板口令或 URL query（供「口令直达」按钮与启动路由共用）。</summary>
        public static bool TryParseAny(string textOrQuery, out DeepLinkShareIntent intent)
        {
            if (TryParseToken(textOrQuery, out intent)) return true;
            return TryParseQuery(textOrQuery, out intent);
        }

        /// <summary>剥离聊天展示正文中的 #TJC:id# / #BR:id# / #DUEL:id# 标记，保留干净的人类可读文本。</summary>
        public static string StripShareToken(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string stripped = StripSinglePrefix(text, TrialCardTokenPrefix);
            stripped = StripSinglePrefix(stripped, BattleReportTokenPrefix);
            stripped = StripSinglePrefix(stripped, OpenDuelTokenPrefix);
            return stripped;
        }

        public static string FormatTrialCardShareTitle(string entryTitle, uint totalRounds)
        {
            string safeEntry = string.IsNullOrWhiteSpace(entryTitle) ? UiText.Get(UiTextIds.UI_TRIALJOURNAL_0022) : entryTitle;
            return UiText.Format(UiTextIds.GAME_SHARE_TITLE_TJC_FMT, safeEntry, totalRounds);
        }

        public static string FormatBattleReportShareTitle(string ownerName, uint totalRounds, uint underdogDeficitPct)
        {
            string safeOwner = string.IsNullOrWhiteSpace(ownerName) ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0050) : ownerName;
            if (underdogDeficitPct >= 12u)
                return UiText.Format(UiTextIds.GAME_SHARE_TITLE_BR_UNDERDOG_FMT, safeOwner, underdogDeficitPct, totalRounds);
            return UiText.Format(UiTextIds.GAME_SHARE_TITLE_BR_FMT, safeOwner, totalRounds);
        }

        public static string FormatOpenDuelShareTitle(string challengerName)
        {
            string safeChallenger = string.IsNullOrWhiteSpace(challengerName) ? UiText.Get(UiTextIds.UI_ATTRIBUTE_0050) : challengerName;
            return UiText.Format(UiTextIds.GAME_SHARE_TITLE_DUEL_FMT, safeChallenger);
        }

        public static string FormatBattleReportChatDraft(Match.BattleShareCardView card)
        {
            if (card == null || card.ShareId == 0UL) return string.Empty;
            string title = FormatBattleReportShareTitle(card.OwnerName, card.TotalRounds, card.UnderdogDeficitPct);
            string token = BuildChatToken(DeepLinkShareKind.BattleReport, card.ShareId);
            return CombineWithinChatLimit(title, token);
        }

        public static string FormatOpenDuelChatDraft(ulong challengeId, string challengerName, string rulesSummary = null)
        {
            if (challengeId == 0UL) return string.Empty;
            string title = FormatOpenDuelShareTitle(challengerName);
            if (!string.IsNullOrWhiteSpace(rulesSummary))
                title = title + " (" + rulesSummary.Trim() + ")";
            string token = BuildChatToken(DeepLinkShareKind.OpenDuelInvite, challengeId);
            return CombineWithinChatLimit(title, token);
        }

        private static string CombineWithinChatLimit(string body, string token)
        {
            const int maxChars = 120;
            if (string.IsNullOrEmpty(body)) return token;
            string combined = body + " " + token;
            if (combined.Length <= maxChars) return combined;
            int keep = Math.Max(0, maxChars - token.Length - 1);
            return keep > 0 ? body.Substring(0, keep) + " " + token : token;
        }

        private static bool TryExtractTagId(string text, string prefix, out ulong parsedId)
        {
            parsedId = 0UL;
            if (string.IsNullOrEmpty(text)) return false;
            int start = text.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (start < 0) return false;
            int numStart = start + prefix.Length;
            int end = text.IndexOf(TokenSuffix, numStart, StringComparison.Ordinal);
            if (end <= numStart) return false;
            string slice = text.Substring(numStart, end - numStart);
            return ulong.TryParse(slice, NumberStyles.None, CultureInfo.InvariantCulture, out parsedId) && parsedId != 0UL;
        }

        private static string StripSinglePrefix(string text, string prefix)
        {
            int start = text.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (start < 0) return text;
            int end = text.IndexOf(TokenSuffix, start + prefix.Length, StringComparison.Ordinal);
            if (end < 0) return text;
            string before = text.Substring(0, start).TrimEnd();
            string after = text.Substring(end + TokenSuffix.Length).TrimStart();
            if (before.Length == 0) return after;
            if (after.Length == 0) return before;
            return before + " " + after;
        }
    }
}
