# Keymorra Desktop 1.0.2 安装与维护

## 系统要求

- Windows 10 或 Windows 11，64 位版本。
- 安装和运行需要当前 Windows 用户的普通文件写入权限；创建二维码防火墙规则时可能需要管理员确认。
- 二维码分享需要电脑和手机处于同一可信局域网。

安装包没有购买商业 Authenticode 代码签名证书。首次运行时，Windows Defender SmartScreen 可能显示“未知发布者”提示。请先核对文件大小与 SHA-256，再决定是否运行。

## 安装文件

- 文件名：`KeymorraDesktop-1.0.2.exe`
- 大小：`16,624,640` 字节
- SHA-256：`78d0f785157c3434d9bbe7133c2a28d4cb0d2703b7acafd4cf104fbe25b29883`

可在 PowerShell 中校验：

```powershell
Get-FileHash .\KeymorraDesktop-1.0.2.exe -Algorithm SHA256
```

## 安装步骤

1. 运行 `KeymorraDesktop-1.0.2.exe`。
2. 选择“程序与资源目录”。默认是 `C:\Keymorra Desktop`。
3. 选择“数据存储目录”。默认是 `C:\Keymorra Desktop\Data`。
4. 保持勾选“在桌面创建 Keymorra Desktop 快捷方式”。
5. 点击“安装并打开”。

安装器会：

- 停止当前同名运行实例；
- 写入 `KeymorraDesktop.exe`、`KeymorraDesktop.ico` 和 HarmonyOS Sans 字体；
- 写入 `install.config` 与 `version.txt`；
- 创建桌面快捷方式 `Keymorra Desktop.lnk`；
- 创建或刷新名为 `Keymorra Desktop QR Local Subnet` 的防火墙规则；
- 安装完成后按选项启动程序。

如果数据目录中已有保险库，安装器不会覆盖该数据。

## 目录含义

```text
<程序目录>\
  KeymorraDesktop.exe
  KeymorraDesktop.ico
  fonts\HarmonyOS_Sans_SC_Regular.ttf
  fonts\HarmonyOS_Sans_SC_Bold.ttf
  install.config
  version.txt

<数据目录>\
  vault.avlt
  pending.avlt
  settings.avlt
  backups\*.avlt
  logs\...
```

数据文件由 Windows DPAPI 当前用户范围加密。`install.config` 只保存程序和数据的绝对路径，不包含密钥或密码。

## 首次使用

1. 设置本地账号名称。
2. 设置至少 10 个字符的密码，并再次确认。
3. 进入密钥页后先添加一条测试密钥或导入本机扫描结果。
4. 在“备份”页立即创建一份手动备份。
5. 如需手机复制，先测试二维码页面，再决定是否保留临时防火墙规则。

## 二维码端口与防火墙

- 临时端口：`47825`
- 防火墙规则名：`Keymorra Desktop QR Local Subnet`
- 仅允许：`LocalSubnet` 远程地址
- 令牌有效期：5 分钟
- 失效条件：首次成功读取密钥后立即失效

二维码分享通过局域网 HTTP 完成。请只在可信 Wi-Fi 或受你控制的网络中使用。用完后可关闭程序；令牌不会写入保险库。

如 Windows 防火墙弹窗要求授权，请只允许“专用网络”，不需要开放公用网络。

## 升级与重装

1. 退出当前 Keymorra Desktop。
2. 在“备份”页确认最近一份备份可下载。
3. 运行新版本安装器，确认仍指向原来的数据和程序目录。
4. 安装后打开程序，验证密钥数量、备份目录和二维码页面。

安装器不会自动卸载旧文件；它会用当前安装包中的程序、图标和字体覆盖同名资源。

## 手动移除

此版本没有独立卸载程序。如需手动移除：

1. 在程序中先创建并导出需要的备份。
2. 完全退出 Keymorra Desktop。
3. 删除桌面快捷方式 `Keymorra Desktop.lnk`。
4. 删除所选程序目录。
5. 仅在确认不再需要数据时删除数据目录。
6. 在管理员 PowerShell 中删除防火墙规则：

```powershell
Get-NetFirewallRule -DisplayName 'Keymorra Desktop QR Local Subnet' -ErrorAction SilentlyContinue |
  Remove-NetFirewallRule
```

DPAPI 备份只能由原来的 Windows 用户解密。删除数据目录前，请确认另有可恢复的备份。

## 常见问题

### 二维码页面打不开

- 确认手机和电脑在同一 Wi-Fi。
- 确认电脑网络类型为“专用网络”。
- 检查防火墙规则是否引用当前安装目录中的 `KeymorraDesktop.exe`。
- 路由器若启用了“AP 隔离”或“客户端隔离”，设备之间无法互访，需要在路由器中关闭。
- 令牌 5 分钟后会过期，请重新打开二维码。

### 导入 `.avlt` 提示无法解密

Desktop 导入的是 DPAPI 备份。文件必须由当前 Windows 用户在可用的 Windows 环境中生成。单文件网页导出的 AES-GCM JSON `.avlt` 不适用于 Desktop，反之亦然。

### 迁移到另一台电脑

DPAPI 数据不能直接跨电脑解密。请先在旧电脑中逐条迁移或使用临时二维码/剪贴板复制；单文件网页备份则可在知道密码的任意浏览器中导入。
