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
- **窗口刷新约定**：
  - 静态文本组件可挂载 `LocalizedTmpText`，`OnEnable` 自动绑定并订阅、`OnDisable` 对称退订；
  - 动态窗口/托管弹窗在宿主 `MonoBehaviour` 的 `OnEnable` 订阅 `UiText.LanguageChanged`、`OnDisable`/`OnDestroy` 对称退订，回调先判存活状态后刷新全部可见文本。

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
