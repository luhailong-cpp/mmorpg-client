# Unity 2D 骨骼动画插件、角色接入评估与换电脑必装 Skills / 工具复原指南

> **日期**：2026-12-02  
> **适用仓库**：`mmorpg-client`（所有路径均使用仓库相对路径，换电脑无需修改路径）  
> **引擎版本**：`7000.0.0a22`（以 `ProjectSettings/ProjectVersion.txt` 为唯一事实源）  
> **双形态约束**：同时满足「微信 / 抖音小游戏（WebGL2 单线程、显存/首包受限）」与「iOS / Android 原生 App（IL2CPP / AOT）」（详见 [Docs/rules/minigame-and-app-platforms.md](../rules/minigame-and-app-platforms.md)）  
> **关联文档**：[character-unity-2d-skeletal-rig-01.md](character-unity-2d-skeletal-rig-01.md)、[character-3d-to-2d-sprite-pipeline.md](character-3d-to-2d-sprite-pipeline.md)、[tools/unity_2d_rig/README.md](../../tools/unity_2d_rig/README.md)、总仓 `docs/rules/required-skills.md`（8 仓精选 80 项必装 Skills 权威事实源）

---

## 1. 需求分析

1. 为 `mmorpg-client` 安装 Unity 官方 2D 骨骼动画插件 `com.unity.2d.animation`，支持 2D 角色分件骨骼动画、`SpriteLibrary` / `SpriteResolver` 表情与部位换图，以及按需扩展 `SpriteSkin` 网格蒙皮变形。
2. 明确评估已完成的 `01_ice_sword_girl` 2D 骨骼角色工程及 `Blender 3D 转 2D` 角色管线是否需要用新插件重做，避免重复返工。
3. 将完整的包版本、依赖锁、待收口隐患与新电脑复原步骤落盘为仓库内文档，确保**换一台电脑拉取仓库后即可自动还原环境并继续开发，不需要重新搜索或重装插件**。

---

## 2. 已安装插件清单与换机自动复原机制

### 2.1 当前已锁定的 UPM 依赖（单一事实源：`Packages/manifest.json` + `Packages/packages-lock.json`）

| 包名 | 锁定版本 | 来源 | 作用 |
|---|---:|---|---|
| `com.unity.2d.animation` | `18.0.1` | Unity Registry (`https://packages.unity.com`) | Unity 官方 2D 骨骼动画核心包（含 Skinning Editor、`SpriteSkin`、`SpriteLibrary`、`SpriteResolver` 及内置 2D IK） |
| `com.unity.2d.sprite` | `1.0.0` | Built-in | Sprite Editor 基础包 |
| `com.unity.2d.common` | `17.0.1` | Unity Registry（传递依赖） | 2D 公共运行时与编辑器几何/网格工具 |
| `com.unity.burst` | `2.0.0` | Built-in（传递依赖） | Burst 编译器支持（原生 App 蒙皮加速） |
| `com.unity.collections` | `7.0.0` | Built-in（传递依赖） | 原生集合容器（2D Animation 依赖） |
| `com.unity.modules.animation` | `1.0.0` | Built-in（传递依赖） | Unity Animator / `AnimationClip` 运行时模块 |
| `com.unity.modules.uielements` | `1.0.0` | Built-in（传递依赖） | 编辑器工具栏 UI 支持 |
| `com.unity.modules.imageconversion` | `1.0.0` | Built-in（传递依赖） | 纹理编码/转换支持 |

> **为什么换电脑不用重装**：Unity Package Manager 依据 Git 仓库中的 `Packages/manifest.json` 与 `Packages/packages-lock.json` 自动还原全部包。只要这两个文件随 Git 提交推送，新电脑使用与 `ProjectSettings/ProjectVersion.txt` 一致的 Unity 版本打开工程即可自动下载完全相同的版本（`Library/PackageCache` 属于本地缓存，不入 Git）。

### 2.2 可选扩展包与弃用包备忘

- **可选：`com.unity.2d.psdimporter`（Unity `7000.0.0a22` 配套版本 `17.0.1`）**
  - **当前状态**：未安装。
  - **何时补装**：仅当后续决定直接把多层 `.psb`（如 `01_ice_sword_girl_rig.psb`）导入 `Assets/` 并在 Unity Skinning Editor 里直接绑骨/自动建 Prefab 时，再向 `Packages/manifest.json` 添加 `"com.unity.2d.psdimporter": "17.0.1"`。
- **严禁安装：`com.unity.2d.ik`**
  - 在 Unity `7000.0.0a22` 内置清单中已标记为 `deprecated`（`removeOnProjectUpgrade: true`），2D IK 功能已整合进 `com.unity.2d.animation`，切勿手动再装旧包。

---

## 3. 思想分析与技术路线裁决（已有角色要不要重做？）

### 3.1 结论速览

| 现有角色资产 / 管线 | 是否需要用 2D Animation 重做 | 核心依据 |
|---|---|---|
| `01_ice_sword_girl` 2D 骨骼工程（`character-unity-2d-skeletal-rig-01.md`） | **不用推倒重做**；只需在 Unity 中执行一键构建菜单落地 Prefab，并按视觉需要决定是否局部补 `SpriteSkin` 蒙皮 | 该工程本身即在 `com.unity.2d.animation@18.0.1` 锁定之后编写，`IceSwordGirl2DRigBuilder.cs` 已直接 `using UnityEngine.U2D.Animation;` 并接入 `SpriteLibrary` / `SpriteResolver`。 |
| `Blender 3D 转 2D 8向序列帧` 管线（`character-3d-to-2d-sprite-pipeline.md`，孙悟空/四大名著） | **完全不需要** | 该路线离线 3D 渲染出 2D 序列帧直接喂给现有精灵播放器，零蒙皮开销且原生支持 8 方向斜俯视；与 2D 骨骼动画属于**互斥的两种角色生产路线**，应先对比实机效果再统一主路线，避免同一角色两头重复投入。 |

### 3.2 `01_ice_sword_girl` 现状拆解：Cutout 刚体分件 vs `SpriteSkin` 软体蒙皮

当前 `IceSwordGirl2DRigBuilder.cs` 搭建的是 **Cutout 刚体分件骨骼**（14 根普通 `Transform` 骨骼层级 + 12 个独立 `SpriteRenderer` 绕关节 Pivot 旋转），**尚未使用 `SpriteSkin` 网格蒙皮变形**：

- **保留刚体分件（不重做）的适用场景**：
  - 优先保证微信/抖音小游戏（WebGL2 单线程）20 单位同屏最低 CPU 开销（零蒙皮顶点计算）。
  - 冰剑（`weapon_ice_sword`）、道家蓝符（`prop_talisman`）、头部（`head_normal` / `head_hit`）、躯干（`torso`）、靴腿（`leg_front` / `leg_back`）这类硬质/整体部件本身就适合刚体挂接。
- **局部升级 `SpriteSkin` 软体蒙皮的适用场景**：
  - 实机预览 `idle` / `run` / `attack` 后，若觉得以下柔性部件整块绕单点旋转显得偏硬（纸片摆动感明显），仅需对这 4 个部件使用 **Sprite Editor → Skinning Editor** 添加多节链式骨骼与网格权重并挂 `SpriteSkin`：
    1. `hair_back`（后披波浪长发）
    2. `hair_tassel`（发冠垂坠蓝珠流苏）
    3. `skirt_front`（前裙摆与玉珠流苏）
    4. `skirt_back`（后层宽摆裙尾）

---

## 4. 漏洞分析与待收口清单（换机继续开发必看）

1. **Prefab 与 30fps 动画资产尚未实际生成**
   - 现状：截至记录时间，`Assets/Prefabs/World/Characters/` 目录下尚无 `01_ice_sword_girl_2DRig.prefab`，`Assets/Art/Characters/2DRig/01_ice_sword_girl/Animations30fps/` 下的 `.anim` 与 `.controller` 也未落地。
   - 处理：在 Unity 编辑器顶部菜单运行 `Tools → Qdao → 2D Rig → Build 01_ice_sword_girl 2D Skeletal Rig (30fps)` 生成全套资产后，务必将产物及对应 `.meta` 一并提交入仓。
2. **头部切脸机制存在双轨并存隐患**
   - 现状：`Assets/Editor/Unity2DRig/IceSwordGirl2DRigBuilder.cs` 给 `Part_head_normal` 挂了 `SpriteLibrary` + `SpriteResolver`（`Face/Normal` ↔ `Face/Hit`）；但运行时 `Assets/Scripts/World/Qdao2DSkeletalActorController.cs` 仍直接修改 `_headRenderer.sprite = _hitHeadSprite`（因为 `Assets/Scripts/MmorpgClient.asmdef` 未引用 `Unity.2D.Animation.Runtime`）。
   - 风险：虽然 `SpriteResolver.LateUpdate()` 仅在 hash 变化时覆写 `SpriteRenderer.sprite`，但在对象重新启用、动画重置或后续接入 `SpriteResolver` 关键帧时可能出现状态互相覆盖。
   - 收口二选一（任选其一即可，勿并存）：
     - **方案 A（推荐，走标准 2D Animation）**：在 `Assets/Scripts/MmorpgClient.asmdef` 的 `references` 中加入 `"Unity.2D.Animation.Runtime"`，把 `Qdao2DSkeletalActorController` 的切脸改为调用 `SpriteResolver.SetCategoryAndLabel("Face", "Hit")` / `"Normal"`；
     - **方案 B（零额外运行时程序集依赖）**：移除 `IceSwordGirl2DRigBuilder.cs` 中挂载的 `SpriteLibrary` / `SpriteResolver` 与 `SpriteLibraryAsset`，统一由 `_headRenderer.sprite` 切换。
3. **`.psb` 源文件未入客户端仓库且 PSD Importer 未安装**
   - 现状：多层 `.psb` 仅生成在外部图仓目录，客户端当前采用 13 张独立清洗 PNG + `rig_blueprint.json` 装配；如换机后要直接编辑 `.psb`，需同步图仓并补装 `com.unity.2d.psdimporter: 17.0.1`。
4. **双形态（WebGL2 + IL2CPP）性能与防裁剪红线**
   - WebGL2 单线程不支持 Burst 多线程 Job；若后续对柔性部件启用 `SpriteSkin`，需严格控制网格顶点数并实测 20 单位同屏帧耗时。
   - 若运行时代码直接反射或通过 `SpriteLibrary` / `SpriteResolver` 动态解析标签，IL2CPP 打包前须确认不被代码裁剪。

---

## 5. 设计分析与全仓相对路径资产索引

换电脑后按以下相对路径定位所有相关文件（全部位于 `mmorpg-client/` 下）：

- **Unity 版本与包锁**：
  - `ProjectSettings/ProjectVersion.txt`
  - `Packages/manifest.json`
  - `Packages/packages-lock.json`
- **设计文档**：
  - `Docs/design/unity-2d-animation-plugin-and-rig-handoff.md`（本文件）
  - `Docs/design/character-unity-2d-skeletal-rig-01.md`
  - `Docs/design/character-3d-to-2d-sprite-pipeline.md`
- **客户端脚本与程序集**：
  - `Assets/Scripts/MmorpgClient.asmdef`
  - `Assets/Scripts/World/Qdao2DSkeletalActorController.cs`
  - `Assets/Editor/Unity2DRig/IceSwordGirl2DRigBuilder.cs`
- **角色拆件与生成输出**：
  - `Assets/Art/Characters/2DRig/01_ice_sword_girl/rig_blueprint.json`
  - `Assets/Art/Characters/2DRig/01_ice_sword_girl/Parts/*.png`（及对应 `.meta`）
  - 生成目标：`Assets/Prefabs/World/Characters/01_ice_sword_girl_2DRig.prefab`、`Assets/Art/Characters/2DRig/01_ice_sword_girl/01_ice_sword_girl_SpriteLibrary.asset`、`Assets/Art/Characters/2DRig/01_ice_sword_girl/Animations30fps/*`
- **离线拆件工具与自动化测试**：
  - `tools/unity_2d_rig/build_2d_rig_assets.py`
  - `tools/unity_2d_rig/README.md`
  - `tools/tests/test_unity_2d_rig_assets.py`
  - `tools/client_compile_check.ps1`

---

## 6. 步骤分析与执行步骤（原机提交 + 换机零重做复原）

### 6.1 当前电脑提交前核对清单（确保换机可无缝续接）

1. 确认 `Packages/manifest.json` 含 `"com.unity.2d.animation": "18.0.1"` 且 `Packages/packages-lock.json` 已锁定 `com.unity.2d.animation` 与 `com.unity.2d.common`。
2. 在 Unity 编辑器点击菜单 `Tools → Qdao → 2D Rig → Build 01_ice_sword_girl 2D Skeletal Rig (30fps)`，检查 `01_ice_sword_girl_2DRig.prefab`、5 条 `30fps` `.anim`、`AnimatorController` 与 `SpriteLibraryAsset` 全部生成且无 Console 报错。
3. 确认所有新增资产与脚本均带齐 `.meta`，切勿提交 `Library/`、`Temp/`、`Logs/`。
4. 运行离线编译体检与 Python 资产单测确认全绿后，再按授权执行提交推送。

### 6.2 换新电脑后的复原步骤（无需重新安装插件）

在 `mmorpg-client` 仓库根目录按序执行：

1. **拉齐仓库与对应版本 Unity**：克隆仓库，确认本机已安装与 `ProjectSettings/ProjectVersion.txt` 一致的 Unity 版本（当前为 `7000.0.0a22`）。
2. **打开工程自动拉包**：用该版本 Unity 打开 `mmorpg-client` 工程，等待 Package Manager 按 `Packages/manifest.json` 与 `Packages/packages-lock.json` 自动下载并缓存 `com.unity.2d.animation@18.0.1` 及其依赖（无需手动去 Package Manager 搜索安装）。
3. **验证插件生效**：
   - 在 Unity `Window → Package Manager → In Project` 确认 `2D Animation` 版本为 `18.0.1`；
   - 选中 `Assets/Art/Characters/2DRig/01_ice_sword_girl/Parts/hair_back.png` 打开 `Sprite Editor`，左上角下拉菜单可见 **Skinning Editor**。
4. **运行编译与工具单测验收**：
   ```powershell
   pwsh -File tools/client_compile_check.ps1
   python -m unittest discover -s tools/tests -p test_unity_2d_rig_assets.py -v
   ```
5. **按需重新生成或升级蒙皮**：
   - 修改了 `rig_blueprint.json` 或拆件图后，执行菜单 `Tools → Qdao → 2D Rig → Build 01_ice_sword_girl 2D Skeletal Rig (30fps)` 刷新 Prefab；
   - 若决定补装 `.psb` 导入器，在 `Packages/manifest.json` 的 `dependencies` 中加入 `"com.unity.2d.psdimporter": "17.0.1"`，回到 Unity 自动解析并锁定 `packages-lock.json` 即可。

---

## 7. 换电脑必须安装的 Skills 与开发工具总清单（一键复原，不用重找）

> **权威口径提醒**：全局必装 AI Skills 以**总控仓 `docs/rules/required-skills.md`（8 仓白名单精选 80 项，零冲突防截断版）**为唯一事实源；子仓内旧版 `Docs/rules/required-skills.md`（618 项全量版）会导致上下文截断与同域技能冲突，**新电脑严禁使用 `-s *` 全量盲装，也严禁把编码 Skills 装进 `~/.codex/skills`**（Codex 仅独立用于作图/美术技能）。

### 7.1 必装 AI Agent Skills（8 仓精选 80 项 + 原生 `ponytail` 去重）

| 序号 | 仓库 / 工具 | GitHub 地址 | 精选数 | 核心用途 |
|---:|---|---|---:|---|
| 1 | **mattpocock/skills**（指定必装） | https://github.com/mattpocock/skills | 9 | 需求拷问、垂直切片 TDD、架构重构、领域建模、一手调研 |
| 2 | **DietrichGebert/ponytail**（指定必装） | https://github.com/DietrichGebert/ponytail | 6 | 懒惰资深工程师模式：最小完整改动、反过度工程、代码审计评审 |
| 3 | **obra/superpowers** | https://github.com/obra/superpowers | 9 | 交付前实跑验真、四阶段根因排障、分步计划、子 Agent 并行 |
| 4 | **affaan-m/ECC** | https://github.com/affaan-m/ECC | 31 | 对抗验证、安全/上线体检、C++/Go/Java/Python/C#/DB/K8s/逆向 |
| 5 | **anthropics/skills** | https://github.com/anthropics/skills | 8 | Skill 创建评测、前端 UI、Playwright、MCP、办公文档处理 |
| 6 | **addyosmani/agent-skills** | https://github.com/addyosmani/agent-skills | 6 | 证伪挑刺、五维评审、Spec 驱动、性能/可观测/上下文工程 |
| 7 | **wshobson/agents** | https://github.com/wshobson/agents | 10 | AI 暗病扫描、竞争假设并行排障、Unity ECS、内存安全、Go/Python/SQL |
| 8 | **Graphify-Labs/graphify**（`graphifyy`） | https://github.com/Graphify-Labs/graphify | 1（CLI + Skill） | 本地确定性 AST 知识图谱解析与检索 |

**Windows PowerShell 一键安装（白名单 80 项，不含 `codex`）**：

```powershell
# 1) 安装 7 个 GitHub Skill 仓库到 claude-code / gemini-cli / antigravity / cursor / github-copilot（不含 codex）
$agents = "claude-code gemini-cli antigravity cursor github-copilot"

$directRepos = @{
    "mattpocock/skills"       = "codebase-design domain-modeling grill-me grilling improve-codebase-architecture pr research tdd writing-for-agents"
    "DietrichGebert/ponytail" = "ponytail ponytail-audit ponytail-debt ponytail-gain ponytail-help ponytail-review"
    "obra/superpowers"        = "dispatching-parallel-agents executing-plans finishing-a-development-branch receiving-code-review subagent-driven-development systematic-debugging using-git-worktrees verification-before-completion writing-plans"
    "addyosmani/agent-skills" = "code-review-and-quality context-engineering doubt-driven-development observability-and-instrumentation performance-optimization spec-driven-development"
}
foreach ($kv in $directRepos.GetEnumerator()) {
    cmd /c "npx --yes skills add $($kv.Key) -g -a $agents -s $($kv.Value) -y --copy"
}

$largeRepos = @{
    "anthropics/skills" = "docx frontend-design mcp-builder pdf pptx skill-creator webapp-testing xlsx"
    "affaan-m/ECC"      = "continuous-learning-v2 conventional-commit-review council council-multi-model cpp-coding-standards cpp-testing csharp-testing database-migrations docker-patterns dotnet-patterns gan-style-harness golang-patterns golang-testing java-coding-standards kubernetes-patterns latency-critical-systems leanrea mysql-patterns production-audit python-patterns python-testing redis-patterns santa-method search-first security-review skill-stocktake springboot-patterns springboot-tdd springboot-verification strategic-compact terminal-ops"
    "wshobson/agents"   = "ai-debt-detector async-python-patterns go-concurrency-patterns memory-safety-patterns parallel-debugging protocol-reverse-engineering python-performance-optimization sql-optimization-patterns unity-ecs-patterns uv-package-manager"
}
foreach ($kv in $largeRepos.GetEnumerator()) {
    $dir = Join-Path $env:TEMP ("skill-" + ($kv.Key -replace "/", "-"))
    if (Test-Path $dir) { Remove-Item -Recurse -Force $dir }
    git clone --depth 1 --filter=blob:none "https://github.com/$($kv.Key).git" $dir
    cmd /c "npx --yes skills add `"$dir`" -g -a $agents -s $($kv.Value) -y --copy"
    Remove-Item -Recurse -Force $dir
}

# 2) 安装第 8 项 Graphify CLI 与平台 Skill
pip install --user graphifyy   # 或: uv tool install graphifyy
graphify install --platform claude
graphify install --platform antigravity-windows
graphify install --platform copilot
graphify install --platform agents

# 3) 原生 ponytail 插件去重（Claude Code / Antigravity 装了原生 ponytail 插件时必跑，避免双份重名）
$ponytailSkills = @("ponytail","ponytail-audit","ponytail-debt","ponytail-gain","ponytail-help","ponytail-review")
if (Test-Path "$env:USERPROFILE\.gemini\config\plugins\ponytail\skills") {
    $ponytailSkills | ForEach-Object { Remove-Item -Recurse -Force "$env:USERPROFILE\.gemini\config\skills\$_" -ErrorAction SilentlyContinue }
}
if (Get-ChildItem "$env:USERPROFILE\.claude\plugins\cache\ponytail\ponytail\*\skills" -ErrorAction SilentlyContinue) {
    $ponytailSkills | ForEach-Object { Remove-Item -Recurse -Force "$env:USERPROFILE\.claude\skills\$_" -ErrorAction SilentlyContinue }
}
```

- **原生规则插件补充**（仅装 `ponytail`，不叠加其他重型全局插件）：
  - Claude Code 会话内：`/plugin marketplace add DietrichGebert/ponytail` → `/plugin install ponytail@ponytail`
  - Antigravity：`~/.gemini/config/plugins/ponytail/`
- **Skill 数量验收口径**：`~/.agents/skills` = `80`、`~/.copilot/skills` = `80`、`~/.claude/skills` = `74`（+ 原生 `ponytail` 6 项 = `80`）、`~/.gemini/config/skills` = `74`（+ 原生 `ponytail` 6 项 = `80`，且与 `plugins/*/skills` 零重名）。

---

### 7.2 必装本地开发与美术管线工具总表

#### A. 全员必装基础工具（克隆、拉仓、装 Skill、离线编译体检）

| 工具 | 推荐版本 / 要求 | 核心用途与验证命令 |
|---|---|---|
| **Git + Git LFS** | Git ≥ 2.45 + `git-lfs` ≥ 3.5（安装后必跑 `git lfs install`） | 拉取多仓与美术大文件实图；验证：`git --version && git lfs version` |
| **PowerShell 7 (`pwsh`)** | ≥ 7.4 | 执行总仓 `scripts/bootstrap.ps1` 与客户端 `tools/*.ps1`；验证：`pwsh --version` |
| **Node.js（含 `npx`）** | LTS ≥ 20（支持 `npx skills add`） | 安装全局 AI Skills；验证：`node --version && npx --version` |
| **Python 3（含 `pip` 或 `uv`）** | Python ≥ 3.11 | 运行 `graphifyy`、2D 骨骼拆件、3D→2D 后处理、UI 切图与脚本单测；验证：`python --version` |
| **Python 必装三方库** | `graphifyy`、`pillow`、`opencv-python`、`numpy` | 2D 拆件与 PSB 打包（`tools/unity_2d_rig/build_2d_rig_assets.py`）、Blender 帧后处理（`tools/blender_3d_to_2d/pack_qdao_delivery.py`）与知识图谱硬依赖 |

一键安装必装 Python 库：

```powershell
pip install --user graphifyy pillow opencv-python numpy
python -c "import PIL, cv2, numpy; print('OK:', PIL.__version__, cv2.__version__, numpy.__version__)"
```

#### B. Unity 客户端研发必装工具

| 工具 | 推荐版本 / 要求 | 核心用途与验证命令 |
|---|---|---|
| **Unity Hub + Unity Editor** | 严格匹配 `ProjectSettings/ProjectVersion.txt`（当前 `7000.0.0a22`） | 打开 `mmorpg-client` 并自动按 `Packages/manifest.json` + `packages-lock.json` 还原 `com.unity.2d.animation@18.0.1` 等全部 UPM 插件 |
| **.NET SDK** | ≥ 8.0（含 Roslyn `csc.dll`） | 运行 `pwsh -File tools/client_compile_check.ps1`（~2s 离线编译体检）；验证：`dotnet --version` |
| **C# IDE（二选一）** | Visual Studio 2022+ 或 JetBrains Rider | 客户端脚本调试与代码跳转（对应 `manifest.json` 里的 IDE 插件） |

#### C. 角色 / 美术与全栈联调按需必装工具

| 工具 | 推荐版本 / 要求 | 何时必装与说明 |
|---|---|---|
| **Blender LTS** | `4.2 LTS` 或 `4.5 LTS`（装在默认路径或加入 `PATH`） | 运行 `tools/blender_3d_to_2d/run_pipeline.ps1`（3D 模型批渲染 2D 8向序列帧）时必装，脚本自动探测 `blender.exe` |
| **本机生图 API 密钥工具（仓库外）** | `%LOCALAPPDATA%\DaoGameImageApi\` 下的 `Invoke-ImageApi.ps1` + `Manage-Keys.ps1` + DPAPI 加密 `keys.dpapi.json` | 需在本机调用 `gpt-image-2.6-sunburst (max)` 生图/修图时配置；**严禁将任何明文 API Key 写入 Git 仓库** |
| **Go** | ≥ 1.24 | 改动 `.proto`/配表运行 `.\gen.bat` 或跑权威服务端 `xuanming-server-mmo-cpp` Go 微服务时必装（`protoc` 由权威服务端仓提供） |
| **JDK 21 / C++ 工具链** | JDK 21；MSVC / CMake | 仅在需要本地启动 `xuanming-server-mmo`（Java 21 服务端）或编译 `xuanming-server-mmo-cpp` C++ 节点时必装 |

---

### 7.3 换新电脑全链路一键复原与总验收

```powershell
# 1. 克隆总仓并一键拉齐 5 个一级子仓（同时写入 ignore=all / update=none 防误覆盖保护）
git lfs install
git clone https://github.com/luyuan-cpp/xuanming-ai-workspace.git xuanming-workspace
cd xuanming-workspace
pwsh -File scripts/bootstrap.ps1

# 2. 安装必装 Python 库 + 按 7.1 节脚本安装 80 个精选全局 AI Skills

# 3. 核验本地工具链就绪
git --version; git lfs version; pwsh --version; dotnet --version; node --version; python --version
python -c "import PIL, cv2, numpy; print('Python Imaging OK')"

# 4. 用与 mmorpg-client/ProjectSettings/ProjectVersion.txt 一致的 Unity 打开 mmorpg-client，自动拉齐全部 UPM 插件

# 5. 客户端编译体检与 2D 骨骼资源单测验收
cd mmorpg-client
pwsh -File tools/client_compile_check.ps1
python -m unittest discover -s tools/tests -p test_unity_2d_rig_assets.py -v
```

