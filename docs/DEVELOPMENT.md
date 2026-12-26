# 开发与构建

## 环境

- Windows 10/11
- Windows PowerShell 5.1 或 PowerShell 7
- .NET Framework 4.x 自带的 `csc.exe`
- Git 2.x
- 新版 Chromium 浏览器用于测试单文件网页

## 构建 Desktop 1.0.2

在仓库根目录运行：

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\build-desktop.ps1
```

脚本会生成：

```text
build\KeymorraDesktop.exe
build\KeymorraDesktop-1.0.2.exe
```

`build/` 已写入 `.gitignore`，属于构建中间目录。发布前应把安装器复制到 `release/windows/` 并重新生成校验值。

构建脚本嵌入的资源名与安装器源码保持一致：

- `KeymorraDesktop.qrcode.js`
- `KeymorraDesktop.Payload.exe`
- `KeymorraDesktop.Payload.ico`
- `KeymorraDesktop.Payload.regular.ttf`
- `KeymorraDesktop.Payload.bold.ttf`

## 生成自定义单文件网页

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\configure-html.ps1 `
  -Template .\release\web\Keymorra-Web-2.0.0.html `
  -Config .\config\html-config.example.json `
  -Output .\dist\Keymorra-Web-2.0.0-custom.html
```

## 发布前检查

1. 确认 `release/windows/KeymorraDesktop-1.0.2.exe` 的大小和 SHA-256 与清单一致。
2. 确认 `release/web/Keymorra-Web-2.0.0.html` 不包含外置脚本、样式表、字体或业务接口。
3. 在浅色与深色模式下分别检查登录、密钥列表、空状态、备份页和窄屏布局。
4. 在临时 Windows 用户或测试目录中完成一次安装、桌面快捷方式创建、首次账号设置、添加/复制/删除、备份与二维码连接测试。
5. 检查 Git 变更中没有 `.avlt`、日志、`install.config`、真实路径、私钥或明文测试密钥。
6. 用 `Get-FileHash` 重新计算文件哈希并更新 `release/SHA256SUMS.txt`。

## 测试数据

请使用明显虚构的短测试值，不要粘贴真实 API Key。测试完成后删除临时保险库、备份和浏览器存储。不要为了排错把真实 `vault.avlt` 或 `settings.avlt` 上传到 Issue。

## 版本约定

- Desktop 当前版本：`1.0.2`
- 单文件 Web 当前版本：`2.0.0`

发布新版本时同时更新：

- `src/desktop/installer/KeymorraDesktopSetup.cs` 中的版本文本；
- 安装器文件名与输出路径；
- `docs/CHANGELOG.md`；
- 根 README 的下载表和版本号；
- 单文件网页底部署名中的版号；
- `release/SHA256SUMS.txt`。
