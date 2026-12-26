# Keymorra

Keymorra 是一套只在本机工作的 API Key 管理系统，面向需要频繁查找、复制和维护开发密钥的个人用户。项目提供两个相互独立的产品：原生 Windows 桌面端和无需服务器的单文件离线网页。

产品当前由 [ZhiyePeng](https://github.com/ZhiyePeng) 维护。

## 下载

| 产品 | 当前版本 | 文件 | 适用场景 |
| --- | --- | --- | --- |
| Keymorra Desktop | 1.0.2 | [KeymorraDesktop-1.0.2.exe](release/windows/KeymorraDesktop-1.0.2.exe) | Windows 上安装后直接使用；支持本机扫描、二维码转发、目录备份和 DPAPI 加密 |
| Keymorra Web 离线版 | 2.0.0 | [Keymorra-Web-2.0.0.html](release/web/Keymorra-Web-2.0.0.html) | 下载后直接双击；零安装、零服务器，数据保存在当前浏览器 |

发布文件的大小和校验值见 [release/SHA256SUMS.txt](release/SHA256SUMS.txt)。

## 两个产品的边界

Keymorra Desktop 与 Keymorra 单文件网页是两条独立产品线。它们共享品牌和核心的密钥管理体验，但运行方式、加密方式和数据位置不同：

- **Desktop** 是原生 WinForms 程序，直接读写本机文件。保险库由 Windows DPAPI 当前用户密钥保护，程序不依赖浏览器或网页管理服务。
- **单文件 HTML** 完全在浏览器内运行，资源全部内嵌。保险库使用密码派生密钥和 AES-GCM 加密，只保存在当前浏览器的 `localStorage`。
- **Desktop 的 `.avlt` 与离线网页的 `.avlt` 不通用。** 前者属于 Windows 当前用户的 DPAPI 二进制备份，后者是使用网页密码加密的 JSON 备份。
- 两个产品之间不会自动同步数据。需要迁移时，请在各自产品中导出备份，并遵守对应产品的解密条件。

仓库中的 `src/web-host` 还保留了先前本机服务网页版的源码，供维护完整网页功能时参考。它不是桌面端的运行依赖，也不是单文件网页运行时的必需部分。

## 快速开始

### Windows 桌面端

1. 下载并运行 [KeymorraDesktop-1.0.2.exe](release/windows/KeymorraDesktop-1.0.2.exe)。
2. 在安装界面选择程序目录和数据目录，默认位于 `C:\Keymorra Desktop` 与 `C:\Keymorra Desktop\Data`。
3. 安装器写入程序、图标与 HarmonyOS Sans 字体，创建桌面快捷方式，并为二维码临时端口添加仅限本地子网的防火墙规则。
4. 首次打开时设置账号和密码，随后即可管理密钥。

完整步骤见 [docs/DESKTOP-INSTALL.md](docs/DESKTOP-INSTALL.md)。

### 单文件离线网页

1. 下载 [Keymorra-Web-2.0.0.html](release/web/Keymorra-Web-2.0.0.html)。
2. 用新版 Edge 或 Chrome 直接打开该文件。
3. 首次打开时设置账号和至少 10 位密码，然后建立离线保险库。
4. 在“备份”页定期导出加密 `.avlt` 文件。

单文件版不会发起业务网络请求，也不需要启动本地服务。浏览器配置被清理后数据可能丢失，因此加密文件备份是正式的数据保全方式。

## 核心能力

- 首次设置账号与密码，后续只验证密码。
- API 密钥的新增、搜索、查看、复制、编辑和删除。
- 原生桌面端支持扫描环境变量和常见配置文件，并支持二维码限时、一次性分享。
- 修改前自动备份、每日备份、手动备份、恢复、导入与批量清理。
- 用户名修改、头像上传、浅色与深色模式。
- 全部界面资源离线提供，包括图标、二维码组件与 HarmonyOS Sans 字体。
- 单文件网页的默认主题、自动锁定时间和作者署名可通过 JSON 在构建时配置，生成结果仍然只有一个 HTML 文件。

详细功能矩阵见 [docs/FEATURES.md](docs/FEATURES.md)，产品定位与说明见 [docs/PRODUCT.md](docs/PRODUCT.md)。

## HTML 配置方案

[config/html-config.example.json](config/html-config.example.json) 提供可直接使用的配置示例，[config/html-config.schema.json](config/html-config.schema.json) 描述字段约束。

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\configure-html.ps1 `
  -Template .\release\web\Keymorra-Web-2.0.0.html `
  -Config .\config\html-config.example.json `
  -Output .\dist\Keymorra-Web-2.0.0-custom.html
```

配置只在生成文件时写入 HTML，运行时不读取外置 JSON，也不会访问网络。配置文件中禁止放置 API Key、密码或其他秘密。完整说明见 [docs/HTML-CONFIG.md](docs/HTML-CONFIG.md)。

## 仓库结构

```text
release/
  windows/          桌面端安装包
  web/              单文件离线网页
config/             HTML 构建配置示例与 schema
tools/              构建与配置脚本
src/desktop/        原生 Windows 桌面端源码
src/web-host/       可选的本机服务网页版源码
docs/               产品、功能、安装、配置和安全文档
```

## 安全与备份

- 桌面端数据使用 Windows DPAPI 当前用户范围保护；备份无法跨 Windows 账号解密。
- 桌面端二维码分享只绑定临时端口 `47825`，仅允许本地子网访问；令牌 5 分钟过期，首次读取后立即失效。
- 单文件网页不上传密钥，业务运行时不需要网络；请在创建保险库或发生重要修改后导出备份。
- 本项目不保存用户密钥数据库。请不要把真实 `.avlt` 文件、`install.config`、日志或导出的明文密钥提交到版本库。

安全模型和已知限制见 [docs/SECURITY.md](docs/SECURITY.md)。

## 文档

- [产品说明](docs/PRODUCT.md)
- [详细功能](docs/FEATURES.md)
- [桌面端安装与维护](docs/DESKTOP-INSTALL.md)
- [单文件 HTML 配置](docs/HTML-CONFIG.md)
- [架构与数据流](docs/ARCHITECTURE.md)
- [安全模型](docs/SECURITY.md)
- [开发与构建](docs/DEVELOPMENT.md)
- [版本记录](docs/CHANGELOG.md)

## 作者

GitHub：[ZhiyePeng](https://github.com/ZhiyePeng)
