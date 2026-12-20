<div align="center">

# 📦 CodexMove

### 换台 Windows 电脑，打开原来的项目，接着上次的对话做。

![Windows x64](https://img.shields.io/badge/Windows_10_%2F_11-x64-1266AB?style=flat-square)
![Version](https://img.shields.io/badge/Version-1.0.1-00685B?style=flat-square)
![Runtime](https://img.shields.io/badge/.NET_Framework-4.8-6241A7?style=flat-square)
![Local](https://img.shields.io/badge/Transfer-Offline-087F5B?style=flat-square)

**[⬇️ 下载 Windows 便携版](https://github.com/afishing/CodexMove/raw/refs/heads/main/CodexMove-Windows-x64.zip)**　·　[📖 快速上手](#quickstart)　·　[🧪 测试记录](#tests)　·　[🛟 常见问题](#faq)

</div>

你在台式机上和 Codex 调了半天时区问题，准备换到笔记本继续。代码可以复制，但**哪些方案试过、上次卡在哪里、为什么改了这个函数**，都在原来的几条对话里。偏偏笔记本上还有别的项目，不能直接覆盖整个 `.codex` 目录。

CodexMove 把**一个本地项目的文件和匹配的会话**装进一个 ZIP。到新电脑后，你可以先核对会话标题，再把项目恢复到新目录。工具会备份目标机的会话索引，追加迁入的记录，遇到重复会话或已有目录就停止。

> [!WARNING]
> 这是非官方工具，会直接写入目标机的 Codex 本地 SQLite 索引。请先备份重要数据，保留原电脑上的项目，验证成功后再清理。**迁移包未经加密，只导入自己制作的包，切勿公开上传。**

## 👀 看一次实际操作

| 🖥️ 原电脑 · 先核对再导出 | 💻 新电脑 · 指定新目录后导入 |
| :---: | :---: |
| [![导出预览。旅途手账项目匹配到四条会话，其中一条已归档。](export.png)](export.png) | [![导入预览。新项目将放入 E 盘的 Workspace 文件夹。](import.png)](import.png) |
| `D:\Projects\旅途手账` → 📦 `旅途手账.zip` | 📦 `旅途手账.zip` → `E:\Workspace\旅途手账` |

*点击图片放大。界面取自程序控件，项目名、路径与聊天标题均为演示数据。*

## 💡 它具体帮你省了哪些事？

| 你的顾虑 | CodexMove 怎么处理 |
| --- | --- |
| 🎯 只想搬一个项目 | 从本地索引匹配项目和工作目录。先显示会话标题、总数和归档数量，便于发现遗漏。 |
| 🧳 还有没提交的代码 | 按目录复制普通文件，包括隐藏文件、独立的 `.git` 目录和未提交的修改。无 Git 仓库也可用。 |
| 🧭 新电脑盘符变了 | 更新索引、会话元数据和恢复设置中的项目路径。聊天正文中提过的旧路径按原文保留。 |
| 🛡️ 新电脑上已经有其他项目 | 写入前创建 SQLite 快照。使用新项目目录和新增记录，拒绝覆盖同名目录或重复会话 ID。 |
| 🔎 担心复制时文件损坏 | 导出后重新读取 ZIP，导入时再次按清单核对文件长度和 SHA-256。 |
| 🔌 两台电脑无法同时联网 | 导出、检查和导入都在本地进行，可以用可信的移动硬盘传输。程序本身无需 API Key。 |

如果你只想搬源代码，直接复制目录即可。如果两台电脑已连接，且项目使用同一个 Git 仓库，也可以用 [Codex 官方移交功能](https://learn.chatgpt.com/zh-Hans/docs/remote-connections) 逐条转移聊天。CodexMove 适合一次搬走多条匹配会话，或需要离线中转的情况。

<a id="quickstart"></a>
## 🚀 快速上手

### ① 准备两台电脑

- [ ] 两台电脑均运行 **Windows 10 / 11 x64** 和 **.NET Framework 4.8**。
- [ ] 两边使用同一 Codex 账号和工作空间，建议先更新到相同版本，分别打开过本地项目。
- [ ] 选择普通、单文件夹的本地项目。保存全部修改，先独立备份重要数据。
- [ ] [下载工具 ZIP](https://github.com/afishing/CodexMove/raw/refs/heads/main/CodexMove-Windows-x64.zip)，解压到单独的工具文件夹。保持 `CodexMove.exe.config` 与 `CodexMove.exe` 同目录。无需安装或管理员权限。

> [!TIP]
> 有两个 ZIP。**下载的工具包要解压**，双击里面的 `CodexMove.exe`。**自己导出的迁移包不用解压**，在新电脑的导入页面直接选择它。

### ② 🖥️ 原电脑导出

1. 打开原项目聊天，按 <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>C</kbd> 复制工作目录，确认它是要迁移的项目根目录。记下需要保留的会话标题和归档数量。
2. 等当前回复结束，完全退出 ChatGPT、Codex、相关终端和编辑器插件。
3. 启动 CodexMove，选 **原电脑 / 导出项目**，粘贴路径并点 **检查会话**。
4. 核对列表。**列表中的会话都会迁移**，单击一行仅高亮显示。同一目录下的独立会话也可能列入。若有遗漏或混入其他会话，先停下核对。
5. 将 ZIP 保存到项目和 Codex 数据目录之外的私有本地目录。勾选确认，点 **生成迁移包**。等待校验完成，再把迁移包和工具带到新电脑。

### ③ 💻 新电脑导入

1. 保存工作，完全退出新电脑上的 ChatGPT、Codex 和相关插件。
2. 启动工具，点 **新电脑 / 导入项目**，选中自己导出的 ZIP。
3. 选择已有的上级目录，核对自动补全后的项目路径。例如选择 `E:\Workspace`，新建的项目将位于 `E:\Workspace\旅途手账`。最后一级文件夹必须尚不存在。
4. 确认会话数量、目标路径、索引和备份目录，勾选确认，点 **备份并导入**。操作期间不要打开 Codex 或拔出磁盘。
5. 完成后记录备份路径，重启 Codex。若侧栏没有新项目，按 <kbd>Ctrl</kbd> + <kbd>O</kbd> 打开新目录，并搜索原会话标题。

### ④ ✅ 验证后再清理

- [ ] 打开一条旧对话，检查最早和最后几条消息。归档会话仍然保留在归档中。
- [ ] 核对当前工作目录确实是新路径，并检查文件权限。迁入的会话默认按只读、按需审批处理。
- [ ] 核对未提交的文件和项目资源。开发环境、依赖及外部服务可能需要重新配置。
- [ ] 打开新电脑原有的其他项目，确认它们的会话也能继续。

可以在迁入的会话里用这句话检查恢复效果。

> 先不要改文件。请告诉我当前项目目录，概括上次完成的内容，列出还没解决的问题。

<a id="scope"></a>
## 🧩 迁移范围

| 状态 | 内容 |
| --- | --- |
| ✅ 支持 | 普通项目文件、空目录、隐藏文件、匹配的本地 JSONL 会话、归档标记、会话 ID、部分父子任务关系。 |
| 🟡 需核对 | 同目录的独立聊天、已改变原始路径的对话、版本差异、项目外引用、旧权限和历史命令。缺失或不受支持的记录可能被跳过，请检查预览提示。 |
| ⛔ 不支持 | 云端独有的聊天、WSL / UNC 路径、多根目录、关联 Git 工作树、目录链接、云占位文件、压缩的 `.jsonl.zst` 记录。 |
| 🧰 另行设置 | 登录状态、个人记忆、插件、外部附件与数据库、置顶和分组、系统级工具链及全局配置。 |

它适合一次性迁移。两台机器各自修改同一会话之后，程序无法合并分叉的聊天历史。重复导入时会整批停止。

## 🔐 迁移包里有什么？

```text
旅途手账.zip
├─ project/                  项目文件，可能包含 .git 和 .env
├─ history/
│  ├─ sessions/              匹配的原始会话
│  └─ archived_sessions/     匹配的归档会话（如有）
├─ manifest.json             路径、会话元数据、文件清单
└─ manifest.sha256           清单校验值
```

**保护迁移包就像保护你的源代码和聊天记录。** 包里可能有密钥、提示词、工具输出、账号标识、绝对路径、Git 历史与钩子。校验值能发现传输损坏，无法证明文件来源可信。请避免公开网盘、共享目录和自动同步位置。

程序根据 `CODEX_HOME` 定位会话，默认使用 `%USERPROFILE%\.codex`。索引目录支持 `CODEX_SQLITE_HOME`。如果你还在 `config.toml` 中单独配置了 `sqlite_home`，请先确认预览中的路径与实际使用的索引一致。工具不会自行解析该配置。

目标机的索引快照存放在 `%CODEX_HOME%\project-migration-backups\` 下的独立目录，具体以界面为准。**快照包含目标机其他项目的私密索引**，请留在本机。数据库写入采用事务，断电或强退仍可能留下未完成的文件副本。不要直接用快照覆盖正在使用的索引。

<a id="tests"></a>
## 🧪 实际测了什么？

在 Windows 隔离目录中，使用 Codex CLI `0.178.0-alpha.5` 的应用服务创建模拟会话，分别测试旧式与分页式历史。每轮原电脑有 **2 条待迁移会话**，目标电脑已有 **1 条会话**。

| 验证项 | 旧式 legacy | 分页式 paginated |
| --- | :---: | :---: |
| 迁入两条会话，保留原有一条 | ✅ | ✅ |
| 恢复后读到用户消息和助手回复 | ✅ | ✅ |
| 恢复时工作目录和项目根路径均指向新目录 | ✅ | ✅ |
| 再次导入同一批记录、写入已有目录均被阻止 | ✅ | ✅ |

分页会话在首次恢复后才重建了可读历史。以上是**本机合成数据测试**，未覆盖所有桌面端版本、真实账号跨机登录或云端服务。下面的回归脚本单独测试文件和数据库逻辑，无需登录 Codex。

<details>
<summary><b>🛠️ 从源码构建、运行回归测试和校验下载包</b></summary>

在 Windows x64 上下载并解压仓库源码，或克隆仓库。在项目目录中打开 PowerShell，先阅读脚本再执行。构建使用 .NET Framework 自带的 64 位 C# 编译器与 Windows 的 `winsqlite3.dll`，无需 NuGet。

```powershell
.\Test.ps1
.\Build.ps1
```

- [Test.ps1](Test.ps1) 在独立的临时目录运行 [Regression.cs](Regression.cs)。覆盖项目筛选、文件改动检测、过期预览、归档、索引备份、路径更新、重复导入以及人为制造写入失败后的事务回滚。
- [Build.ps1](Build.ps1) 将程序、配置和快速指南打包为 `build\CodexMove-Windows-x64.zip`。
- [Window.cs](Window.cs) 提供中文界面，[Transfer.cs](Transfer.cs) 负责清单和迁移，[LogMapper.cs](LogMapper.cs) 处理路径，[LocalDb.cs](LocalDb.cs) 负责 SQLite 读写与备份。

本仓库提供的 1.0.1 便携包未做商业代码签名。对从顶部链接下载的 ZIP 执行以下命令，可与下方 SHA-256 比较。自行编译的包会因构建时间等因素而不同。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\CodexMove-Windows-x64.zip
```

```text
57FC7ABF47AD9D02B10625E5203FE9B348A1F446366D4C52F2B2F0DC5BE72520
```
</details>

<a id="faq"></a>
## 🛟 常见问题

<details>
<summary><b>没有匹配到会话，或者数量偏少？</b></summary>

核对选中的目录和原会话的工作目录。项目子目录、其他工作树、另一工作空间、无本地记录的云端任务都可能不匹配。先回原机确认会话能打开，并检查预览中的遗漏提示。程序至少需要一条可迁移的会话。
</details>

<details>
<summary><b>提示 Codex 仍在运行，或数据库结构不同？</b></summary>

检查系统托盘和编辑器插件是否仍在运行。若索引结构不一致，两边更新到相同版本并各启动一次，退出后从原机重新导出。请勿靠修改数据库文件名或手工删表来强行导入。
</details>

<details>
<summary><b>为什么不能导入到已经复制好的代码目录？</b></summary>

迁移包里已经包含代码。请选择一个独立的新路径。若提示相同会话 ID 已存在，请先查找之前导入的聊天，换目录也不会让程序覆盖它。
</details>

<details>
<summary><b>导入后聊天为空，或只想取回项目文件？</b></summary>

先打开目标项目，再按原标题搜索并恢复聊天，查看归档列表。若仍无内容，请保留两边数据和备份。可以在单独的空目录中解压本人生成的 ZIP，从 `project/` 取回文件。`history/` 保留原始记录，请勿整目录替换本机 `.codex`。
</details>

## 💬 反馈问题

欢迎[提交 Issue](https://github.com/afishing/CodexMove/issues/new)。请写下 Windows 版本、两端 Codex 版本、出错步骤和脱敏后的错误提示。**请勿附上迁移 ZIP、数据库、清单、原始会话或含个人路径的截图。**

参考 [Codex 本地项目与聊天](https://learn.chatgpt.com/zh-Hans/docs/projects) 和 [本地会话存储说明](https://learn.chatgpt.com/docs/reference/troubleshooting#feedback-and-logs)。CodexMove 是独立的社区工具，与 OpenAI 无隶属关系。
