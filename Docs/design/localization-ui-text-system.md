# 客户端多语言文案表与 UI 取词接口接入设计

> **完整跨端技术设计（含需求/设计/思想/漏洞/步骤/执行六维分析）见权威服务端仓**：  
> `xuanming-server-mmo-cpp/docs/design/localization-ui-text-system.md`  
> 本文档为客户端仓（`mmorpg-client`）侧的开发与接入规范，确保只查阅客户端仓的研发与 AI Agent 具备完整上下文。

---

## 1. 客户端代码使用规范（强制）

### 1.1 严禁在业务与 UI 代码中新增硬编码中文
- 新增或改造的 UI 显示文案、提示语、按钮文字、格式化模板，统一在权威服务端仓 `data/localization/UiText.xlsx` 登记并重新导表（`.\gen.bat`），客户端代码只通过生成的常量 ID 取词：
  ```csharp
  using MmorpgClient.Localization;

  // 1. 静态文案
  label.text = UiText.Get(UiTextIds.CURRENCY_GOLD);

  // 2. 带动态参数的模板（严禁拆成前后缀拼接，避免英文/日文语序错乱）
  countdownText.text = UiText.Format(UiTextIds.BATTLE_CHALLENGE_COUNTDOWN_FMT, seconds);

  // 3. 服务端 Tip 错误码多语言文案（同源复用 Tip.xlsx + TipText.xlsx）
  string tip = UiText.FormatTip(tipId, parameters);
  ```
- **诊断日志和异常文案不走本地化表**，直接写英文，见 [日志英文约定与守卫](../rules/naming-and-boundaries.md#中文协作与英文日志约定)。
- **新文案怎么入表**（2026-12-18 补）：现在按目录分工作簿（`UI/` → `UiText_Ui.xlsx`，`Game/` → `UiText_Game.xlsx`，`World/`、`Net/` → `UiText_WorldAndCore.xlsx`），在服务端仓 `tools/scripts/client_hardcoded_text_xlsx_patch.py` 的 `ADDITIONS` 里加一行再运行；ID 写表时才取，多个窗口同时加文案不抢号。
- **判断状态不比较界面文字**：颜色、去重、是否选中、是否同一状态，一律看业务字段（如冷却看 `BlockReason`，未选中用空值表示、显示时再取文字）。切语种后文字变了，按文字判断就会错。
- **守卫**：`Assets/Tests/EditMode/Localization/PlayerTextLiteralTests.cs` 列出 `Assets/Scripts` 里所有含中文的字符串和字符字面量（注释、`[Tooltip]`/`[Header]` 参数不算）。
  - 谁跑、何时跑：客户端代码有改动，Gemini 就跑 `pwsh -File tools/run_localization_tests.ps1`（只查这条加 `-Filter PlayerText`）；Unity EditMode 全量里也有。客户端 CI 没有 Unity 作业（12-18 删了，原因写在 `.github/workflows/ci.yml` 的注释里），不会替你跑。
  - 红了怎么办：玩家看得见的，按上一条入表，代码改成 `UiText.Get` / `UiText.Format`；确实不给玩家看的（开发工具、沙盒、与表数据比对的关键字、解析输入用的分隔符、图标字形），登记到测试里的 `ExemptFiles` / `ExemptLiterals` 并写理由。登记过期（源码里已经没有）也会红，删掉登记。
- **禁止手改生成目录**：
  - `Assets/Scripts/Localization/Generated/`（`LocalePack.cs`、`UiTextIds.cs`、`UiLanguageCatalog.cs`）
  - `Assets/StreamingAssets/Localization/`（`locale_*.pb`、`locale_manifest.json`）

### 1.2 运行期切换语言与 UI 实时刷新
- **启动加载**：`AppBootstrap.Awake()` 自动调用 `ClientLocalizationBootstrap.EnsureLoaded(this)`，根据 `ClientLaunchArguments.LanguageOverride`（开发包 `-lang en`）→ `ClientSettings.UiLanguage`（`PlayerPrefs`）→ 默认 `zh_cn` 加载对应 `.pb`。
- **玩家切语言接口**：
  ```csharp
  ClientLocalizationBootstrap.SwitchLanguage(UiLanguageCatalog.En, coroutineHost, ok => { ... });
  ```
  - 桌面/Editor/iOS 同步切换，WebGL2（微信/抖音小游戏）/Android 走单线程 `UnityWebRequest` 协程（内置代次防连点竞态）；
  - 切换成功后原子替换 `UiLocalizationStore` 不可变快照，并触发 `UiText.LanguageChanged`。
- **窗口刷新约定**（2026-12-18 修订）：
  - 固定标签（`label.text = UiText.Get(id)` 赋一次值）不用做任何事：切语种时 `ClientLocalizationBootstrap` 拿 `UiLocalizationStore.SwitchActivePackBytes` 返回的「旧文字对象 → 新文字」对照表，把场景里全部 `TMP_Text`（含隐藏的）就地换掉，UI 文案、Tip、配置表文字三类都在内。按字符串对象认条目，不按内容：两条中文都是「关闭」的条目，英文一个 Close、一个 Off，各换各的。例外：TMP 赋同内容的字符串时保留旧对象，同一标签先后显示两条中文相同的条目，会按先显示的那条换；这种标签请按下一条自己重画。
  - 拼接出来的、带参数的、或缓存了文字副本的，由宿主自己订阅 `UiText.LanguageChanged` 重画：`MonoBehaviour` 在 `Awake` 订阅、`OnDestroy` 退订，普通类在构造时订阅、`Dispose` 退订。现有例子：主界面 HUD、队伍条、任务卡、切线面板、组队窗口、NPC 名牌、庆典头顶字、技能书快照（战斗技能按钮读它）、宠物翻牌资源包。
  - 与设置面板互斥的城内全屏窗口（登记在 `CityPanelRegistry`）切语种时一定已经关掉，重新打开时整体重画或重新请求即可，不用订阅。新窗口要保证打开时整体重画。
  - `LocalizedTmpText` 已没有使用者（固定标签改由上面的统一替换覆盖），新代码不要再挂。

### 1.3 双形态平台与测试纪律
- **纯 C# 可测性**：`UiText` 与 `UiLocalizationStore` 不依赖 `UnityEngine`，`Game/*Model` 与 `Game/*Client` 可直接调用；非 WebGL/Android 环境下若测试未显式初始化，首次取词自动同步加载 `Assets/StreamingAssets/Localization/locale_zh_cn.pb`，隔离单测可调用 `UiText.ResetForTests(disableAutoProbe: true)` 验证空态与降级链。
- **WebGL2 / Android 红线**：严禁绕过 `ClientLocalizationBootstrap` 直接用 `File.ReadAllBytes` 读取 `StreamingAssets/Localization/`。
- **UI 1:1 视觉红线**：迁移既有界面文案时保持中文字面 100% 一致，不在已审批原图界面擅自新增未设计的切换控件；正式语言切换入口面板走标准美术设计交接流程后接入。

---

## 2. 本期样板模块与验证入口

- **样板 1（纯 C# 共享模型 + Tip 格式化）**：
  - `Assets/Scripts/Game/Common/CurrencyLabels.cs`
  - `Assets/Scripts/Game/Role/RoleNameRules.cs`
- **样板 2（uGUI 运行期弹窗 + 实时切语言刷新）**：
  - `Assets/Scripts/UI/Ugui/Battle/BattleChallengePopup.cs`（由 `BattleUiRoot.cs` 订阅 `UiText.LanguageChanged` 对称刷新）
- **验证命令**：
  ```powershell
  pwsh -File tools/sync_tables.ps1
  pwsh -File tools/client_compile_check.ps1
  pwsh -File tools/run_localization_tests.ps1
  ```

---

## 3. 二期接入与全量硬编码清理说明（2026-12-03）

- **配置表多语言自动叠加**：`TableLocalizationApplier.EnsureRegistered()` 在 `ClientLocalizationBootstrap.EnsureLoaded(...)` 启动时自动注册，启动与热切语种时无反射地将 `locale_<lang>.pb` 中 46 张业务配置表的 1,797 个多语言字段叠加生效，切回中文自动还原。
- **服务端系统邮件与全服公告**：`UiText.ResolveServerText(raw, allowLocalizedToken)` 解析 `@@i18n:<id>|<args>` 与 `@@i18n:tbl:<Table>:<rowId>:<field>` 令牌；`MailClient` / `MailUiRoot` / `SocialState` / `SocialUiRoot` 已接入并监听 `UiText.LanguageChanged` 实时刷新；普通玩家聊天强制 `allowLocalizedToken: false` 防伪造。
- **客户端批量抽取工具**（2026-12-13 修订：当时没认出 `Log(...)` 和 `_log?.Invoke(...)`，把一部分诊断日志也抽进了表，工具和日志都已改好）：`tools/LocalizationExtractor.cs` + `tools/run_localization_extractor.ps1` 已完成全客户端（270 + 25 个文件）硬编码中文抽取清理，`Assets/Scripts/UI/` 玩家可见显示文案已全部改为读表；烘焙预制体 `QdaoServerSelect.prefab` 由 `QdaoServerSelectView.Localization.cs` 在启动与热切语种时全量同步读表；39 处 `static readonly` 静态目录表已改为 `UiLocalizationCache<T>` 零分配热切缓存；登录设置与主城设置面板均已提供「简体中文 / English」即时切换入口，英文包达成 100% 覆盖（UI 9,475/9,475、Tip 624/624、配置表 1,797/1,797）。
