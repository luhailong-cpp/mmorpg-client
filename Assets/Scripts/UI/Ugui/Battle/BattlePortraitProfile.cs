using System.Collections.Generic;
using MmorpgClient.UI.Viewport;
using UnityEngine;

namespace MmorpgClient.UI.Ugui.Battle
{
    /// <summary>
    /// 竖屏回合制战斗权威几何规格（1080×1920 逻辑设计空间，左上原点 y 向下）：
    /// - 顶部战斗信息带（y=0..220）：回合数、倒计时环、战况/观战信息，自动避让刘海与小游戏胶囊；
    /// - 中部「上敌下我」10v10 交错舞台（y=260..1400）：敌方两排居上、我方两排居下，相邻脚位 ≥195px 零重叠，
    ///   中央保留 390px 充沛冲刺/法术对轰通道；
    /// - 底部拇指操作区（y=1440..1860）：目标确认条 + 4+3 手动命令大键（全部高度 ≥92px 满足单手 44pt 红线）+ 自动三键。
    /// </summary>
    public static class BattlePortraitProfile
    {
        public const float DesignWidth = UiViewportConstants.PortraitDesignWidthPx;   // 1080
        public const float DesignHeight = UiViewportConstants.PortraitDesignHeightPx; // 1920

        public const float HudTopBand = 220f;
        public const float HudBottomBand = 1436f;

        public const float DepthScaleReferenceY = 1240f;
        public const float DepthScalePerPixel = 0.00018f;

        // 顶部 HUD（避开左侧刘海与右上小游戏胶囊）
        public static readonly Rect TimerRect = new Rect((DesignWidth - 90f) * 0.5f, 24f, 90f, 90f);
        public static readonly Rect PhaseRect = new Rect(28f, 122f, 640f, 34f);
        public static readonly Rect PendingRect = new Rect(28f, 158f, 640f, 28f);
        public static readonly Rect SpectateInfoRect = new Rect(28f, 188f, 640f, 32f);
        public static readonly Rect ChannelBannerRect = new Rect(40f, 226f, 780f, 54f);
        public static readonly Rect ReconnectRect = new Rect(834f, 222f, 206f, 62f);

        // 目标确认 / 取消条（贴舞台下方、命令栏上方）
        public static readonly Rect TargetHintRect = new Rect(34f, 1446f, 474f, 56f);
        public static readonly Rect ConfirmRect = new Rect(522f, 1444f, 250f, 64f);
        public static readonly Rect CancelRect = new Rect(788f, 1444f, 258f, 64f);

        // 底部提示与观战退出
        public static readonly Rect HintRect = new Rect(34f, 1784f, 1012f, 44f);
        public static readonly Rect StopWatchRect = new Rect(760f, 1704f, 286f, 72f);
        public static readonly Rect SurrenderRect = new Rect(34f, 1368f, 186f, 54f);

        // 技能 / 道具弹层（居中偏下，单手拇指易操作）
        public static readonly Rect SkillPanelRect = new Rect(40f, 760f, 1000f, 660f);
        public static readonly Rect ItemPanelRect = new Rect(140f, 920f, 800f, 340f);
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

        /// <summary>计算竖屏「上敌下我」10v10 槽位脚底坐标与深度 y（列序 0..4 从左到右均匀排布）。</summary>
        public static (Vector2 position, float depthYPixels) GetSlotPlacement(bool teamIsMine, int slot)
        {
            slot = Mathf.Clamp(slot, 0, BattleStage.SlotsPerTeam - 1);
            bool back = slot >= BattleStage.FrontRowCount;
            int col = slot % BattleStage.FrontRowCount;
            // 轻微交错（中间略退、两侧略前）形成立体透视且避免相邻血条重合
            float stagger = (col % 2 == 0) ? 0f : (teamIsMine ? -14f : 14f);

            float x;
            float y;
            if (teamIsMine)
            {
                x = (back ? 150f : 135f) + col * 195f;
                y = (back ? 1230f : 1020f) + stagger;
            }
            else
            {
                x = (back ? 150f : 165f) + col * 195f;
                y = (back ? 430f : 630f) + stagger;
            }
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

        /// <summary>竖屏核心交互矩形清单（供 EditMode 零越界与零重叠测试遍历校验）。</summary>
        public static IReadOnlyList<(string Name, Rect Rect)> InteractiveRects()
        {
            var list = new List<(string, Rect)>
            {
                ("PortraitTimer", TimerRect),
                ("PortraitTargetHint", TargetHintRect),
                ("PortraitConfirm", ConfirmRect),
                ("PortraitCancel", CancelRect),
                ("PortraitHint", HintRect),
                ("PortraitStopWatch", StopWatchRect),
                ("PortraitChannelBanner", ChannelBannerRect),
                ("PortraitReconnect", ReconnectRect),
            };
            for (int i = 0; i < 7; i++)
                list.Add(($"PortraitCmd_{(BattleCommand)i}", CommandButtonRect(i)));
            for (int i = 0; i < 3; i++)
                list.Add(($"PortraitAuto_{(AutoBattleCommand)i}", AutoKeyRect(i)));
            return list;
        }
    }
}
