# 单文件 HTML 配置方案

## 运行方式

`Keymorra-Web-2.0.0.html` 是完整的单文件产品。它在构建时已经包含字体、样式、脚本、图标和二维码代码，因此：

- 不启动本地服务；
- 不请求 CDN、接口或远程脚本；
- 不使用外置 CSS、JavaScript、字体或配置文件；
- 可直接双击或拖入新版 Edge/Chrome。

配置采用“构建时写入”方式：工具读取一个普通 JSON，把配置值安全地写进一个新的单文件 HTML。生成后的 HTML 仍可独立复制、离线运行。

## 支持字段

| 字段 | 类型 | 范围 | 作用 |
| --- | --- | --- | --- |
| `defaultTheme` | string | `system` / `light` / `dark` | 设置无查询参数且无已保存偏好时的初始主题 |
| `autoLockMinutes` | integer | 1–1440 | 无操作后清除内存中明文数据的等待时间 |
| `authorName` | string | 1–80 字符 | 作者链接的无障碍名称 |
| `authorUrl` | string | HTTPS，最多 500 字符 | 点击页面底部 Arrebol 署名后打开的地址 |
| `creditText` | string | 1–120 字符 | 页面底部单行署名与版本文字 |

JSON 中只允许以上字段和 `$schema`。不要在配置文件中写入 API Key、主密码、设备码、Cookie 或私有令牌。

## 示例

```json
{
  "$schema": "./html-config.schema.json",
  "defaultTheme": "system",
  "autoLockMinutes": 30,
  "authorName": "ZhiyePeng",
  "authorUrl": "https://github.com/ZhiyePeng",
  "creditText": "Crafted with care, refined through many iterations. v2.0.0"
}
```

## 生成自定义 HTML

在仓库根目录运行：

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\configure-html.ps1 `
  -Template .\release\web\Keymorra-Web-2.0.0.html `
  -Config .\config\html-config.example.json `
  -Output .\dist\Keymorra-Web-2.0.0-custom.html
```

成功后会输出：

- 新 HTML 的绝对路径；
- 文件大小；
- SHA-256。

脚本会检查：

- 模板中的主题、锁定、署名和目标地址均且仅出现一次；
- 字段数量和取值符合产品限制；
- 输出路径不会覆盖输入模板；
- 生成结果仍包含 `crypto.subtle`、`localStorage`、PBKDF2 与 AES-GCM 核心标记。

## 主题优先级

单文件网页按以下顺序选择首次主题：

1. 地址中的 `?theme=light` 或 `?theme=dark`；
2. 当前浏览器已保存的主题偏好；
3. 配置的 `defaultTheme`；
4. `defaultTheme=system` 时使用系统 `prefers-color-scheme`。

因此，用户主动切换过的主题不会被模板默认值覆盖。

## 数据位置与加密

离线网页使用以下浏览器本地存储键：

- `Keymorra.Portable.v1`：当前加密保险库记录；
- `Keymorra.Portable.v1.snapshots`：最近 5 份加密快照；
- `api-vault-theme`：主题偏好。

旧的前缀 `ApiVault.Portable.v1` 会在首次读取时被兼容迁移。

加密参数：

- 密钥派生：PBKDF2-SHA256；
- 迭代次数：250,000；
- 随机盐：24 字节；
- 加密算法：AES-GCM-256；
- IV：12 字节随机值；
- 主密码：只参与浏览器内密钥派生，不写入保险库。

## 备份格式

网页端 `.avlt` 是 UTF-8 JSON，核心字段包括：

```json
{
  "v": 1,
  "kdf": "PBKDF2-SHA256",
  "iterations": 250000,
  "salt": "base64",
  "iv": "base64",
  "data": "base64-ciphertext"
}
```

它只包含密文。导入后仍须输入该备份对应的密码。它不能当作 Keymorra Desktop 的 DPAPI `.avlt` 备份导入。

## 浏览器约束

- 请使用支持 `crypto.subtle` 的新版 Edge、Chrome 或其他现代 Chromium 浏览器。
- `localStorage` 按浏览器和 `file://` 来源策略隔离。更换浏览器、清理站点数据或移动文件后，原保险库可能不可见。
- 正式保存数据应依赖导出的加密 `.avlt` 文件，而不是浏览器配置目录。
- 单文件网页属于离线保险库；它不扫描本机环境变量，不管理外部备份目录，也不提供二维码局域网分享。
