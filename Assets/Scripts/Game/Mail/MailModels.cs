using System;
using System.Collections.Generic;
using System.Linq;
using MmorpgClient.Localization;

namespace MmorpgClient.Game.Mail
{
    public enum MailCategory { All, System, Event, Reward }
    public enum MailOperation { Read, Claim, ClaimAll, Delete, ClearRead, Refresh }

    [Serializable]
    public sealed class MailReward
    {
        public string Name = "", IconKey = "";
        public long Count;
        public uint CurrencyType, ItemConfigId;
        public bool IsCurrency;
        public MailReward Copy() => new() { Name = Name, IconKey = IconKey, Count = Count, CurrencyType = CurrencyType, ItemConfigId = ItemConfigId, IsCurrency = IsCurrency };
    }

    [Serializable]
    public sealed class MailMessage
    {
        public string Id = "", Title = "", Sender = "", Body = "", BannerKey = "", ActivityId = "";
        public string RawTitle = "", RawBody = "";
        public uint SenderTextId;
        public MailCategory Category;
        public long SentAt, ExpiresAt;
        public bool IsRead, Claimed, DeliveryPending, RequiresManual;
        public List<MailReward> Rewards = new();
        public MailMessage Copy() => new() {
            Id = Id, Title = Title, Sender = Sender, Body = Body, RawTitle = RawTitle, RawBody = RawBody,
            SenderTextId = SenderTextId, BannerKey = BannerKey,
            ActivityId = ActivityId, Category = Category, SentAt = SentAt, ExpiresAt = ExpiresAt,
            IsRead = IsRead, Claimed = Claimed, DeliveryPending=DeliveryPending, RequiresManual=RequiresManual,
            Rewards = Rewards?.Where(x => x != null).Select(x => x.Copy()).ToList() ?? new()
        };

        /// <summary>切换客户端语种后按原始服务端多语言令牌即时重算邮件标题、正文与发件人。</summary>
        public void RefreshLocalized()
        {
            if (!string.IsNullOrEmpty(RawTitle))
                Title = UiText.ResolveServerText(RawTitle, allowLocalizedToken: true);
            if (!string.IsNullOrEmpty(RawBody))
                Body = UiText.ResolveServerText(RawBody, allowLocalizedToken: true);
            if (SenderTextId != UiTextIds.None)
                Sender = UiText.Get(SenderTextId);
        }
    }

    public sealed class MailRequest
    {
        public int Generation { get; }
        public MailOperation Operation { get; }
        public IReadOnlyList<string> MessageIds { get; }
        public MailRequest(int generation, MailOperation operation, IEnumerable<string> ids)
        { Generation = generation; Operation = operation; MessageIds = Array.AsReadOnly(ids.ToArray()); }
    }

    /// <summary>Explicit preview fixtures. The production MailUiRoot never calls this class.</summary>
    public static class MailDemoData
    {
        public static List<MailMessage> Create(long now)
        {
            MailReward R(string name, string icon, int count) => new() { Name = name, IconKey = icon, Count = count };
            return new List<MailMessage> {
                new() { Id="midautumn", Category=MailCategory.Event, Title=UiText.Get(UiTextIds.GAME_MAIL_0019), Sender=UiText.Get(UiTextIds.GAME_MAIL_0020),
                    SentAt=now-3600, ExpiresAt=now+6*86400, BannerKey="event-midautumn", ActivityId="preview-midautumn",
                    Body=UiText.Get(UiTextIds.GAME_MAIL_0021),
                    Rewards=new() { R(UiText.Get(UiTextIds.GAME_MAIL_0022),"round_badge_lotus",200),R(UiText.Get(UiTextIds.GAME_MAIL_0023),"icon-pill",10),R(UiText.Get(UiTextIds.GAME_MAIL_0024),"icon-talisman",5),R(UiText.Get(UiTextIds.GAME_MAIL_0025),"icon-chest",1) } },
                new() { Id="maintenance", Category=MailCategory.System, Title=UiText.Get(UiTextIds.GAME_MAIL_0026), Sender=UiText.Get(UiTextIds.GAME_MAIL_0027),
                    SentAt=now-7200, ExpiresAt=now+6*86400,
                    Body=UiText.Get(UiTextIds.GAME_MAIL_0028),
                    Rewards=new() { R(UiText.Get(UiTextIds.GAME_MAIL_0022),"round_badge_lotus",100),R(UiText.Get(UiTextIds.GAME_MAIL_0023),"icon-pill",5) } },
                new() { Id="notice", Category=MailCategory.System, Title=UiText.Get(UiTextIds.GAME_MAIL_0029), Sender=UiText.Get(UiTextIds.GAME_MAIL_0030),
                    SentAt=now-86400, ExpiresAt=now+5*86400,
                    Body=UiText.Get(UiTextIds.GAME_MAIL_0031) },
                new() { Id="adventure", Category=MailCategory.Reward, Title=UiText.Get(UiTextIds.GAME_MAIL_0032), Sender=UiText.Get(UiTextIds.GAME_MAIL_0033),
                    SentAt=now-88000, ExpiresAt=now+5*86400,
                    Body=UiText.Get(UiTextIds.GAME_MAIL_0034),
                    Rewards=new() { R(UiText.Get(UiTextIds.GAME_MAIL_0023),"icon-pill",20),R(UiText.Get(UiTextIds.GAME_MAIL_0035),"icon-scroll",3) } },
                new() { Id="claimed", Category=MailCategory.Reward, Title=UiText.Get(UiTextIds.GAME_MAIL_0036), Sender=UiText.Get(UiTextIds.GAME_MAIL_0037),
                    SentAt=now-2*86400, ExpiresAt=now+4*86400, IsRead=true, Claimed=true,
                    Body=UiText.Get(UiTextIds.GAME_MAIL_0038),
                    Rewards=new() { R(UiText.Get(UiTextIds.GAME_MAIL_0023),"icon-pill",10),R(UiText.Get(UiTextIds.GAME_MAIL_0024),"icon-talisman",2) } },
                new() { Id="expired", Category=MailCategory.Event, Title=UiText.Get(UiTextIds.GAME_MAIL_0039), Sender=UiText.Get(UiTextIds.GAME_MAIL_0020),
                    SentAt=now-8*86400, ExpiresAt=now-86400, IsRead=true,
                    Body=UiText.Get(UiTextIds.GAME_MAIL_0040),
                    Rewards=new() { R(UiText.Get(UiTextIds.GAME_MAIL_0041),"icon-chest",1),R(UiText.Get(UiTextIds.GAME_MAIL_0024),"icon-talisman",3) } }
            };
        }
    }
}
