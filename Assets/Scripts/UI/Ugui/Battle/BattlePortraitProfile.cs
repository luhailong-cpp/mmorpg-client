using System.Collections.Generic;
using MmorpgClient.UI.Viewport;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 竖屏回合制战斗权威几何规格（1080×1920 逻辑设计空间，左上原点 y 向下）：
    /// - 顶部战斗信息带（自动避让刘海与微信/抖音右上角原生胶囊）：
    ///   第 1 行（胶囊左侧 + 中央）：回合框 + 战斗记录钮 + 中央倒计时环（右侧完全留空避让胶囊）；
    ///   第 2 行（胶囊底边之下）：全宽紧凑行动预告条（至多 20 单位零越界）；
    ///   第 3 行：紧凑横排 5 人小队气血/灵力卡（保持 PartyCards/Card_&lt;id&gt;/Portrait 层级路径）；
    /// - 中部「上敌下我」10v10 对称交错舞台：5 列严格关于 x=540 对称（156, 348, 540, 732, 924），
    ///   左右各留 156px 安全边距，相邻脚位 ≥190px 零重叠；
    /// - 底部拇指操作区（自动随 LogicalSafeBottomInsetPx 抬升）：目标确认条 + 4+3 手动命令大键 + 自动三键 + 双排回放台；
    /// - 全部战斗子弹层（技能、战前变阵、战前禁选、状态详情卡、投降表决、记录、观战交流）100% 原生 1080 内排版。
    /// </summary>
    public static class BattlePortraitProfile
    {
        public const float DesignWidth = UiViewportConstants.PortraitDesignWidthPx;   // 1080
        public const float DesignHeight = UiViewportConstants.PortraitDesignHeightPx; // 1920

        public const float HudTopBand = 220f;
        public const float HudBottomBand = 1436f;

        public const float DepthScaleReferenceY = 1240f;
        public const float DepthScalePerPixel = 0.00018f;

        // 顶部第 1 行（xMax <= 585，物理避开右侧微信/抖音小游戏胶囊）
        public static readonly Rect RoundCounterRect = new Rect(24f, 18f, 226f, 58f);
        public static readonly Rect LogButtonRect = new Rect(260f, 20f, 148f, 54f);
        public static readonly Rect TimerRect = new Rect((DesignWidth - 90f) * 0.5f, 14f, 90f, 90f); // x=495..585
        public static readonly Rect TacticalPuzzleBadgeRect = new Rect(24f, 82f, 456f, 54f);

        // 胶囊下方顶部信息与状态横幅
        public const float OrderBarOffsetBelowRow1 = 108f;
        public const float PartyStripOffsetBelowOrderBar = 74f;
        public static readonly Rect PhaseRect = new Rect(28f, 250f, 500f, 32f);
        public static readonly Rect PendingRect = new Rect(540f, 250f, 512f, 30f);
        public static readonly Rect SpectateInfoRect = new Rect(28f, 282f, 500f, 32f);
        public static readonly Rect WinStreakBannerRect = new Rect(732f, 114f, 320f, 58f);
        public static readonly Rect ChannelBannerRect = new Rect(28f, 256f, 800f, 56f);
        public static readonly Rect ReconnectRect = new Rect(840f, 254f, 212f, 60f);

        // 居中禁招 / 亮牌 / 观战战前 / 入场凯旋横幅
        public static readonly Rect BanStripRect = new Rect((DesignWidth - 560f) * 0.5f, 254f, 560f, 56f);
        public static readonly Rect BanStripDetailRect = new Rect((DesignWidth - 820f) * 0.5f, 314f, 820f, 82f);
        public static readonly Rect BanRevealBannerRect = new Rect((DesignWidth - 880f) * 0.5f, 224f, 880f, 200f);
        public static readonly Rect SpectatorPrepBannerRect = new Rect((DesignWidth - 720f) * 0.5f, 252f, 720f, 66f);
        public static readonly Rect ShowcaseBannerRect = new Rect((DesignWidth - 720f) * 0.5f, 248f, 720f, 140f);

        // 舞台下沿辅助功能带（左投降 34..220、中化劲 390..640、右人物详情 654..840、灵宠详情 854..1046，四键同排零重叠）
        public static readonly Rect SurrenderRect = new Rect(34f, 1368f, 186f, 54f);
        public static readonly Rect QuickParryRect = new Rect(390f, 1368f, 250f, 54f);
        public static readonly Rect PingBarRect = new Rect(34f, 1274f, 420f, 84f);
        public static readonly Rect SpectateChatButtonRect = new Rect(34f, 1276f, 220f, 56f);

        // 目标确认 / 取消条（贴舞台下方、命令栏上方）
        public static readonly Rect TargetHintRect = new Rect(34f, 1446f, 474f, 56f);
        public static readonly Rect ConfirmRect = new Rect(522f, 1444f, 250f, 64f);
        public static readonly Rect CancelRect = new Rect(788f, 1444f, 258f, 64f);

        // 底部提示与观战退出
        public static readonly Rect HintRect = new Rect(34f, 1784f, 1012f, 44f);
        public static readonly Rect StopWatchRect = new Rect(760f, 1704f, 286f, 72f);

        // 竖屏全量战斗子弹层（100% 落在 [24..1056] 内，localScale=1.0 原生清晰可读）
        public static readonly Rect LogPanelRect = new Rect(28f, 168f, 720f, 520f);
        public static readonly Rect SpectateChatPanelRect = new Rect(28f, 740f, 680f, 470f);
        public static readonly Rect SkillPanelRect = new Rect(40f, 760f, 1000f, 660f);
        public static readonly Rect ItemPanelRect = new Rect(140f, 920f, 800f, 340f);
        public static readonly Rect StatusCardRect = new Rect((DesignWidth - 760f) * 0.5f, (DesignHeight - 540f) * 0.5f, 760f, 540f);
        public static readonly Rect SurrenderConfirmStripRect = new Rect((DesignWidth - 880f) * 0.5f, 860f, 880f, 92f);
        public static readonly Rect SurrenderVoteStripRect = new Rect((DesignWidth - 940f) * 0.5f, 860f, 940f, 92f);
        public static readonly Rect PrepPanelRect = new Rect(32f, 1116f, 1016f, 688f);
        public static readonly Rect PrepBanPanelRect = new Rect(32f, 536f, 1016f, 566f);
        public static readonly Rect ReplayHighlightStripRect = new Rect(28f, 300f, 248f, 360f);

        // 技能详情浮卡（768×448 原生 1:1 尺寸：列表伴随态停靠面板上方；选目标态自动停靠非目标侧，零遮挡全部可选单位）
        public static readonly Rect SkillDetailPanelDockRect = new Rect(156f, 276f, BattleSkillDetailCard.NativeWidth, BattleSkillDetailCard.NativeHeight);
        public static readonly Rect SkillDetailEnemyTargetRect = new Rect(156f, 880f, BattleSkillDetailCard.NativeWidth, BattleSkillDetailCard.NativeHeight);
        public static readonly Rect SkillDetailAllyTargetRect = new Rect(156f, 236f, BattleSkillDetailCard.NativeWidth, BattleSkillDetailCard.NativeHeight);

        // 手动 7 键（4 + 3 拇指双排大键，全宽 34..1046，所有按键高 ≥ 92px）
        private const float CmdMarginX = 34f;
        private const float CmdRow1Y = 1528f;
        private const float CmdRow1H = 96f;
        private const float CmdRow1Gap = 12f;
        private const float CmdRow2Y = 1640f;
        private const float CmdRow2H = 92f;
        private const float CmdRow2Gap = 16f;

        // 自动三键（角色 / 宠物 / 取消自动，横排底部大拇指区）
        private const float AutoRowY = 1584f;
        private const float AutoRowH = 108f;
        private const float AutoRowGap = 16f;

        // 战报回放双排大拇指控制台（第 1 排 5 键播放控制，第 2 排跳回合 + 数据复盘 + 退出回放）
        private const float ReplayRow1Y = 1532f;
        private const float ReplayRow2Y = 1620f;
        private const float ReplayBtnH = 72f;

        /// <summary>计算竖屏「上敌下我」10v10 槽位脚底坐标与深度 y（5 列严格关于 x=540 对称：156..924）。</summary>
        public static (Vector2 position, float depthYPixels) GetSlotPlacement(bool teamIsMine, int slot)
        {
            slot = Mathf.Clamp(slot, 0, BattleStage.SlotsPerTeam - 1);
            bool back = slot >= BattleStage.FrontRowCount;
            int col = slot % BattleStage.FrontRowCount;
            // 轻微交错（中间略退、两侧略前）形成立体透视且避免相邻血条重合
            float stagger = (col % 2 == 0) ? 0f : (teamIsMine ? -14f : 14f);

            float x = 156f + col * 192f;
            float y = teamIsMine
                ? ((back ? 1230f : 1020f) + stagger)
                : ((back ? 436f : 636f) + stagger);
            return (new Vector2(x, y), y);
        }

        public static float DepthScale(float footY)
            => Mathf.Clamp(1f - (DepthScaleReferenceY - footY) * DepthScalePerPixel, 0.78f, 1.05f);

        public static Vector2 PetReserveOffset(bool teamIsMine)
            => teamIsMine ? new Vector2(0f, -34f) : new Vector2(0f, 34f);

        /// <summary>竖屏底部 4+3 手动命令键矩形（设计坐标 y 向下）。</summary>
        public static Rect CommandButtonRect(int index)
        {
            float usableW = DesignWidth - CmdMarginX * 2f; // 1012
            if (index < 4)
            {
                float w = Mathf.Floor((usableW - CmdRow1Gap * 3f) / 4f); // 244
                return new Rect(CmdMarginX + index * (w + CmdRow1Gap), CmdRow1Y, w, CmdRow1H);
            }
            int col = index - 4;
            float w2 = Mathf.Floor((usableW - CmdRow2Gap * 2f) / 3f); // 326
            return new Rect(CmdMarginX + col * (w2 + CmdRow2Gap), CmdRow2Y, w2, CmdRow2H);
        }

        /// <summary>竖屏自动战斗三键矩形（设计坐标 y 向下）。</summary>
        public static Rect AutoKeyRect(int index)
        {
            float usableW = DesignWidth - CmdMarginX * 2f; // 1012
            float w = Mathf.Floor((usableW - AutoRowGap * 2f) / 3f); // 326
            return new Rect(CmdMarginX + index * (w + AutoRowGap), AutoRowY, w, AutoRowH);
        }

        /// <summary>
        /// 竖屏战报回放双排控件矩形（0=上一回合, 1=暂停, 2=下一回合, 3=倍速, 4=跳至结算, 5=回合输入框, 6=跳转, 7=数据复盘, 8=退出回放）。
        /// </summary>
        public static Rect ReplayControlRect(int index)
        {
            float usableW = DesignWidth - CmdMarginX * 2f; // 1012
            if (index < 5)
            {
                const float gap = 13f;
                float w = Mathf.Floor((usableW - gap * 4f) / 5f); // 192
                return new Rect(CmdMarginX + index * (w + gap), ReplayRow1Y, w, ReplayBtnH);
            }
            return index switch
            {
                5 => new Rect(34f, ReplayRow2Y, 172f, ReplayBtnH),
                6 => new Rect(218f, ReplayRow2Y, 172f, ReplayBtnH),
                7 => new Rect(402f, ReplayRow2Y, 296f, ReplayBtnH),
                _ => new Rect(710f, ReplayRow2Y, 336f, ReplayBtnH),
            };
        }

        /// <summary>竖屏核心交互矩形清单（供 EditMode 零越界与零重叠测试遍历校验）。</summary>
        public static IReadOnlyList<(string Name, Rect Rect)> InteractiveRects()
        {
            var list = new List<(string, Rect)>
            {
                ("PortraitRoundCounter", RoundCounterRect),
                ("PortraitLogBtn", LogButtonRect),
                ("PortraitTimer", TimerRect),
                ("PortraitTargetHint", TargetHintRect),
                ("PortraitConfirm", ConfirmRect),
                ("PortraitCancel", CancelRect),
                ("PortraitHint", HintRect),
                ("PortraitStopWatch", StopWatchRect),
                ("PortraitChannelBanner", ChannelBannerRect),
                ("PortraitReconnect", ReconnectRect),
                ("PortraitSurrender", SurrenderRect),
                ("PortraitQuickParry", QuickParryRect),
            };
            for (int i = 0; i < 7; i++)
                list.Add(($"PortraitCmd_{(BattleCommand)i}", CommandButtonRect(i)));
            for (int i = 0; i < 3; i++)
                list.Add(($"PortraitAuto_{(AutoBattleCommand)i}", AutoKeyRect(i)));
            for (int i = 0; i < 9; i++)
                list.Add(($"PortraitReplay_{i}", ReplayControlRect(i)));
            return list;
        }
    }
}
