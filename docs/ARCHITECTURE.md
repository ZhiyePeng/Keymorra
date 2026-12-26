# 架构与数据流

## 产品划分

```mermaid
flowchart LR
  U[用户] --> D[Keymorra Desktop 1.0.2]
  U --> W[Keymorra Web 2.0.0 单文件 HTML]
  D --> DP[Windows DPAPI]
  D --> F[本地数据目录与 .avlt 备份]
  D --> Q[临时二维码端口 47825]
  Q --> M[可信局域网手机]
  W --> C[浏览器 Web Crypto]
  W --> L[浏览器 localStorage]
```

Desktop 和单文件网页是独立运行入口，不存在相互导入模块、后台进程或数据库连接。

## Desktop

`src/desktop/src` 包含：

- `Core.cs`：账号、密码派生、DPAPI 加解密、保险库模型、备份与恢复。
- `DesktopApp.cs`：WinForms 界面、登录、导航、密钥管理、备份页、账号页和二维码窗口。
- `Scanner.cs`：环境变量与常见配置文件扫描。
- `QrShareHub.cs`：临时 HTTP 分享服务、一次性令牌与手机页面。
- `RuntimePaths.cs`：本机运行路径辅助。

`src/desktop/installer/KeymorraDesktopSetup.cs` 会把主程序、图标和字体作为资源嵌入安装器。安装器选择路径后解包资源、写入配置和版本文件、准备防火墙规则并创建快捷方式。

### 数据流

```mermaid
sequenceDiagram
  participant UI as WinForms
  participant Core as VaultStore
  participant DP as DPAPI
  participant FS as 本地文件
  UI->>Core: 保存保险库
  Core->>FS: 先写自动备份
  Core->>DP: Protect(当前 Windows 用户)
  DP-->>Core: 密文
  Core->>FS: vault.avlt
```

二维码分享只把单条已解锁密钥交给内存中的临时会话，不写入日志、settings 或永久数据库。

## 单文件网页

单文件网页由一个 HTML 组成，内部包含：

- HTML 结构；
- 内嵌 CSS；
- 离线字体与字标；
- 业务 JavaScript；
- Web Crypto 密钥派生与 AES-GCM 加解密；
- 本地存储、快照、导入导出与自动锁定逻辑。

`tools/configure-html.ps1` 不解析或执行页面脚本，只对经过校验的单值表达式进行一次性替换，并验证输出中仍保留加密和存储核心标记。它不会增加运行时依赖。

## 可选 web-host 源码

`src/web-host` 来自先前的本机服务网页版，包括：

- `src/ServerHost.cs`：`127.0.0.1:47821` 本机管理服务；
- `web/`：本机服务网页源码与静态资源；
- `installer/`：本机服务安装逻辑。

这一目录只用于维护和分析完整网页功能，不参与 `KeymorraDesktop-1.0.2.exe` 和 `Keymorra-Web-2.0.0.html` 的启动或构建。

## 状态与备份隔离

| 产品 | 主数据 | 浏览器/系统加密 | 备份 |
| --- | --- | --- | --- |
| Desktop | 数据目录 `vault.avlt` | Windows DPAPI | 同目录或自定义目录的 DPAPI `.avlt` |
| 单文件网页 | `localStorage` 加密记录 | Web Crypto AES-GCM | 浏览器快照或 AES-GCM `.avlt` JSON |
| 可选 web-host | `%LOCALAPPDATA%\Keymorra\data` | Windows DPAPI | 本机服务目录中的 `.avlt` |

三种 `.avlt` 的实际格式和密钥边界不同，不能仅凭扩展名互换。
