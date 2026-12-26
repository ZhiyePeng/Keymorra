# Keymorra Desktop

Keymorra Desktop 是独立于网页端的原生 Windows 桌面产品。它通过 WinForms 窗口直接读写本地加密保险库，不依赖网页服务、浏览器页面或本地 HTTP 管理接口。

版本：1.0.2

## 安装

运行 KeymorraDesktop-Setup.exe。安装界面可分别选择：

- 程序与资源目录，默认 C:\Keymorra Desktop。
- 数据存储目录，默认 C:\Keymorra Desktop\Data。

程序、图标和 HarmonyOS Sans 字体会写入程序目录；保险库、备份和日志写入数据目录。已有数据不会被覆盖。

安装器会创建 Keymorra Desktop.lnk 桌面快捷方式，并可立即启动桌面程序。

## 功能

- 首次账号设置与后续密码解锁。
- API 密钥新增、查看、复制、二维码分享、编辑和删除。
- 环境变量和常见配置文件扫描导入。
- 自动、每日、手动备份与恢复。
- 自定义备份目录、外部 .avlt 备份导入、单份及批量删除。
- 用户名修改、头像上传和默认头像。
- 浅色与深色模式。
- HarmonyOS Sans 字体和全部资源离线提供。
- 二维码分享使用临时端口 47825，仅允许本地子网访问，随机令牌 5 分钟内有效且首次读取后失效。

## 数据安全

数据使用 Windows DPAPI 当前用户保护。备份文件只能由同一 Windows 用户解密。桌面程序不会读取网页端数据目录，但可以在桌面端导入符合当前 Windows 用户加密条件的 .avlt 备份。
