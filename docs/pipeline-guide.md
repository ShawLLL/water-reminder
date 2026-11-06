# 开发流水线 Skill 使用指南

> 本文档是 `.claude/skills/`（mattpocock/skills）+ `docs/agents/` 约定的使用说明书。
> 目标：下次开工时直接照着本文档走，不用再翻 skill 源文件。
> 约定：skill 用 `/skill名` 调用；产出物全部落在本地 markdown，不用 GitHub Issues。

## 1. 这套流水线是什么

核心思想：**先拷问，再落笔，后动手**。

```
对话/想法 ──► /grill-me（拷问磨尖） ──► /to-spec（沉淀规格） ──► /to-tickets（拆工单）
                                                                        │
        ┌───────────────────────────────────────────────────────────────┘
        ▼
/triage（分诊） ──► /implement（按工单实现，配 /tdd） ──► /code-review（双轴审查） ──► 合并
```

配套约定（已在 `docs/agents/` 配置好，skill 会自动遵守）：

- **Issue 跟踪**：本地 markdown，见 `docs/agents/issue-tracker.md`
- **状态标签**：五角色，见 `docs/agents/triage-labels.md`
- **领域文档**：`CONTEXT.md` + `docs/adr/`，见 `docs/agents/domain.md`

## 2. 文件布局（skill 会自动创建，无需手工建）

```
.scratch/
└── <feature-slug>/              # 一个功能一个目录
    ├── spec.md                  # /to-spec 的产出：需求规格
    └── issues/                  # /to-tickets 的产出：一单一文件
        ├── 01-<slug>.md         # 从 01 编号
        └── 02-<slug>.md

CONTEXT.md                       # 领域词汇表（/domain-modeling 惰性创建）
docs/adr/                        # 架构决策记录（0001-xxx.md）
```

每个工单文件头部：

```markdown
Status: ready-for-agent        # 五标签之一
Blocked by: 01                 # 依赖的工单号，全部 resolved 才解锁

## What to build
...
## Acceptance criteria
...
## Comments                     # 讨论记录往后追加
```

## 3. 主干流程：从想法到合并

### 第 1 步 `/grill-me` — 拷问式访谈，磨尖计划

- **什么时候用**：有一个模糊的想法/计划，还没想清楚。
- **做什么**：AI 像面试官一样连环追问，压力测试你的思路，直到计划清晰。
- **产出**：一段磨尖后的对话上下文（还没落盘）。
- 变体：
  - `/grilling` — 拷问一个**已有的**计划、决策或想法。
  - `/grill-with-docs` — 拷问的同时顺手产出 ADR 和词汇表（适合涉及架构决策的改动）。
  - `/loop-me` — 拷问式梳理你想构建的**工作流** spec。

### 第 2 步 `/to-spec` — 把对话沉淀成规格

- **什么时候用**：讨论已经充分，需要落盘。**不做访谈，只做综合**。
- **产出**：`.scratch/<feature>/spec.md`，含 Problem Statement / Solution / User Stories / Implementation Decisions / Testing Decisions / Out of Scope。

### 第 3 步 `/to-tickets` — 拆成 tracer-bullet 工单

- **什么时候用**：spec 就绪，要拆任务。
- **做什么**：按**垂直切片**（每张单都能独立跑通一段价值）拆分，会先跟你确认再落盘；每张单声明 `Blocked by` 阻塞关系。
- **产出**：`.scratch/<feature>/issues/NN-<slug>.md`。

### 第 4 步 `/triage` — 分诊

- **什么时候用**：工单刚拆完、或攒了一批单/PR 要处理。
- **做什么**：给每张单打状态标签，信息不够的用模板补 `needs-info`，把完全想清楚的写成 **agent-ready 简报**（AFK 也能做）。
- 五个标签：`needs-triage`（待分诊）/ `needs-info`（等信息）/ `ready-for-agent`（AI 可独立做）/ `ready-for-human`（需人做）/ `wontfix`（不做）。
- `/triage` 不带参数 = 列出需要关注的单；`/triage <路径或编号>` = 分诊指定单。

### 第 5 步 `/implement` — 按工单实现

- **什么时候用**：开始写代码。
- **做什么**：读 spec 或指定工单 → 实现 → 对照验收标准。过程中可配合：
  - `/tdd` — 红-绿-重构循环，新逻辑优先用它。
  - `/prototype` — 一次性原型验证状态模型/UI 设计（用完即弃，不进主干）。
- 用法：`/implement .scratch/<feature>/issues/01-xxx.md` 或让它自己找 `ready-for-agent` 的单。

### 第 6 步 `/code-review` — 双轴审查

- **什么时候用**：一个分支/一段改动完成后。
- **做什么**：并行两个子代理，分别审 **仓库规范符合度** 和 **spec 符合度**，并排报告。
- 用法：`/code-review since main` / `/code-review <commit或分支>`。

## 4. 特殊场景

| 场景 | 用什么 |
|---|---|
| 超大块工作，决策多到拆不动 | `/wayfinder` — 生成决策地图 map.md + 决策工单，逐个消灭（research/prototype/grilling/task 四类票，靠 `Blocked by` 排序） |
| 需要查证一手资料（API、库行为） | `/research` — 查证后沉淀为仓库内 markdown |
| 领域概念混乱、术语不统一 | `/domain-modeling` — 维护 CONTEXT.md 词汇表 + ADR |
| 疑难 bug / 性能回归 | `/diagnosing-bugs` — 假设-验证诊断循环 |
| merge/rebase 冲突 | `/resolving-merge-conflicts` |
| 会话太长要换新会话 | `/handoff` — 压缩成交接文档给下个 agent |
| 消息没说清想让 AI 重述 | `/wait-what` |
| 不知道该用哪个 skill | `/ask-matt` — 帮你路由 |

## 5. 快速开始示例（照抄即可）

```
你：/grill-me 我想给应用加一个离线缓存功能
（AI 连环追问，你回答，直到计划清晰）

你：/to-spec
（生成 .scratch/offline-cache/spec.md，检查一遍）

你：/to-tickets
（AI 起草垂直切片，跟你确认后写入 .scratch/offline-cache/issues/）

你：/triage
（给每张单打标签）

你：/implement .scratch/offline-cache/issues/01-xxx.md
（实现第一张单；新逻辑可加 /tdd）

你：/code-review since main
（双轴审查，改完收工）
```

## 6. 与 superpowers 插件的边界

superpowers（brainstorming / TDD / systematic-debugging 等）管**过程纪律**，本流水线管**交付物与跟踪**。重叠时优先遵守本 CLAUDE.md 及 `docs/agents/*`；superpowers 技能仅在明确需要时使用。两者可共存：日常走本流水线，调试卡壳时借 `/diagnosing-bugs` 或 superpowers 的 systematic-debugging 均可。

## 7. 完整 skill 速查表

**规划**：`grill-me` 拷问磨尖计划 · `grilling` 拷问已有决策 · `grill-with-docs` 拷问+产出ADR · `to-questionnaire` 把决策变成问卷 · `to-spec` 沉淀规格 · `to-tickets` 拆工单 · `wayfinder` 决策地图 · `loop-me` 梳理工作流 spec

**流程**：`triage` 工单分诊 · `implement` 按单实现 · `tdd` 测试驱动 · `prototype` 一次性原型

**审查/排障**：`code-review` 双轴审查 · `diagnosing-bugs` 疑难 bug 诊断 · `resolving-merge-conflicts` 冲突解决

**文档/交接**：`domain-modeling` 领域词汇+ADR · `research` 调研沉淀 · `handoff` 会话交接 · `claude-handoff` 转后台 agent · `teach` 在工作区学新技能

**设计/基建**：`codebase-design` 深模块设计 · `git-guardrails-claude-code` 拦危险 git 命令 · `setup-pre-commit` 提交前检查 · `setup-ts-deep-modules` 深模块强制 · `scaffold-exercises` 练习脚手架 · `migrate-to-shoehorn` 测试断言迁移 · `wizard` 人生成向导

**写作**：`writing-fragments` 挖素材 · `writing-beats` 组装旅程 · `writing-shape` 塑形成文 · `writing-for-agents` 给 agent 写文档

**导航**：`ask-matt` 不确定用哪个就问它
