using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Media;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Keymorra;

namespace KeymorraDesktopApp
{
    internal static class AppFont
    {
        private static readonly PrivateFontCollection Fonts = LoadFonts();
        private static PrivateFontCollection LoadFonts()
        {
            PrivateFontCollection collection = new PrivateFontCollection();
            string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fonts");
            try
            {
                if (File.Exists(Path.Combine(directory, "HarmonyOS_Sans_SC_Regular.ttf"))) collection.AddFontFile(Path.Combine(directory, "HarmonyOS_Sans_SC_Regular.ttf"));
                if (File.Exists(Path.Combine(directory, "HarmonyOS_Sans_SC_Bold.ttf"))) collection.AddFontFile(Path.Combine(directory, "HarmonyOS_Sans_SC_Bold.ttf"));
            }
            catch { }
            return collection;
        }
        public static Font Create(float size, FontStyle style = FontStyle.Regular)
        {
            if (Fonts.Families.Length > 0) return new Font(Fonts.Families[0], size, style);
            return new Font("Microsoft YaHei UI", size, style);
        }
    }

    internal sealed class EntryDialog : Form
    {
        private readonly TextBox _name = new TextBox();
        private readonly TextBox _provider = new TextBox();
        private readonly TextBox _key = new TextBox();
        private readonly TextBox _notes = new TextBox();

        public string EntryName { get { return _name.Text.Trim(); } }
        public string Provider { get { return _provider.Text.Trim(); } }
        public string KeyText { get { return _key.Text.Trim(); } }
        public string Notes { get { return _notes.Text.Trim(); } }

        public EntryDialog(ApiEntry entry, Color background, Color foreground)
        {
            Text = entry == null ? "添加密钥" : "编辑密钥";
            ClientSize = new Size(520, 430);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = background;
            ForeColor = foreground;
            Font = AppFont.Create(9.5f);

            AddLabel("名称", 24, 22);
            Place(_name, 24, 47, 470); _name.Text = entry == null ? "" : entry.Name;
            AddLabel("服务", 24, 88);
            Place(_provider, 24, 113, 470); _provider.Text = entry == null ? "" : entry.Provider;
            AddLabel("密钥", 24, 154);
            Place(_key, 24, 179, 470); _key.UseSystemPasswordChar = true;
            AddLabel("备注", 24, 220);
            Place(_notes, 24, 245, 470); _notes.Height = 72; _notes.Multiline = true;
            _notes.Text = entry == null ? "" : entry.Notes;
            CheckBox show = new CheckBox { Text = "显示密钥", AutoSize = true, Location = new Point(24, 326) };
            show.CheckedChanged += delegate { _key.UseSystemPasswordChar = !show.Checked; };
            Controls.Add(show);
            Button cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Location = new Point(310, 365), Size = new Size(86, 38) };
            Button save = new Button { Text = "保存", DialogResult = DialogResult.OK, Location = new Point(404, 365), Size = new Size(86, 38), BackColor = Color.FromArgb(133, 206, 209), FlatStyle = FlatStyle.Flat };
            cancel.Click += delegate { Close(); };
            save.Click += delegate
            {
                if (String.IsNullOrWhiteSpace(_name.Text) || String.IsNullOrWhiteSpace(_provider.Text) ||
                    (entry == null && _key.Text.Trim().Length < 8))
                {
                    MessageBox.Show(this, "请完整填写名称、服务和有效密钥。", "Keymorra Desktop", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    DialogResult = DialogResult.None;
                }
            };
            Controls.Add(cancel); Controls.Add(save);
            AcceptButton = save; CancelButton = cancel;
        }
        private void AddLabel(string text, int x, int y) { Controls.Add(new Label { Text = text, AutoSize = true, Location = new Point(x, y) }); }
        private void Place(TextBox box, int x, int y, int width) { box.Location = new Point(x, y); box.Size = new Size(width, 32); Controls.Add(box); }
    }

    internal sealed class QrForm : Form
    {
        public QrForm(string url, string qrScript)
        {
            Text = "Keymorra 二维码分享";
            ClientSize = new Size(430, 520);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            BackColor = Color.FromArgb(246, 251, 249);
            WebBrowser browser = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true };
            string html = "<!doctype html><html><head><meta charset='utf-8'><style>body{margin:0;background:#f6fbf9;color:#07343c;font-family:'Microsoft YaHei',sans-serif;text-align:center}.box{width:360px;margin:28px auto;padding:20px;border:1px solid #d2e5e2;border-radius:20px;background:white}img{width:280px;height:280px}p{color:#55757a;line-height:1.5}</style></head><body><div class='box'><h2>手机扫码复制</h2><div id='qr'>正在生成…</div><p>仅限本机子网 · 5 分钟有效 · 首次读取后失效</p></div><script>" +
                qrScript + "</script><script>var q=qrcode(0,'M');q.addData(" + QuoteJs(url) + ");q.make();document.getElementById('qr').innerHTML=q.createImgTag(7,18);</script></body></html>";
            browser.DocumentText = html;
            Controls.Add(browser);
        }
        private static string QuoteJs(string value)
        {
            return "'" + value.Replace("\\", "\\\\").Replace("'", "\\'").Replace("\r", "").Replace("\n", "") + "'";
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly VaultStore _store;
        private readonly QrShareHub _qr = new QrShareHub();
        private VaultState _state;
        private bool _dark;
        private string _page = "keys";
        private Panel _content = new Panel();
        private Panel _side = new Panel();
        private Dictionary<string, Button> _nav = new Dictionary<string, Button>();
        private Label _sideName = new Label();
        private PictureBox _sideAvatar = new PictureBox();
        private readonly ToolTip _tips = new ToolTip();

        private Color Bg { get { return _dark ? Color.FromArgb(3, 37, 43) : Color.FromArgb(246, 251, 249); } }
        private Color Surface { get { return _dark ? Color.FromArgb(8, 46, 53) : Color.White; } }
        private Color TextColor { get { return _dark ? Color.FromArgb(238, 249, 248) : Color.FromArgb(7, 52, 60); } }
        private Color Muted { get { return _dark ? Color.FromArgb(164, 196, 199) : Color.FromArgb(85, 117, 122); } }
        private Color Border { get { return _dark ? Color.FromArgb(40, 91, 99) : Color.FromArgb(210, 229, 226); } }
        private Color Aqua { get { return Color.FromArgb(133, 206, 209); } }

        public MainForm(VaultStore store)
        {
            _store = store;
            _dark = false;
            Text = "Keymorra Desktop";
            Width = 1320;
            Height = 860;
            MinimumSize = new Size(1080, 700);
            StartPosition = FormStartPosition.CenterScreen;
            Font = AppFont.Create(9.5f);
            BackColor = Bg;
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null) Icon = icon;
            }
            catch { }
            ShowAuthentication();
            Timer timer = new Timer { Interval = 6 * 60 * 60 * 1000 };
            timer.Tick += delegate { try { _store.EnsureDailyBackup(); } catch { } };
            timer.Start();
        }

        private void ShowAuthentication()
        {
            Controls.Clear();
            _state = null;
            Panel card = new Panel { Width = 450, Height = _store.IsInitialized ? 330 : 440, BackColor = Surface };
            card.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Border)) e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
            };
            card.Left = (ClientSize.Width - card.Width) / 2;
            card.Top = (ClientSize.Height - card.Height) / 2;
            Label brand = new Label { Text = "Keymorra", Font = AppFont.Create(24f, FontStyle.Bold), ForeColor = Color.FromArgb(7, 52, 60), AutoSize = true, Location = new Point(36, 32) };
            Label hint = new Label { Text = _store.IsInitialized ? "输入密码解锁本机保险库" : "建立本机账号", ForeColor = Color.FromArgb(85, 117, 122), AutoSize = true, Location = new Point(39, 78) };
            card.Controls.Add(brand); card.Controls.Add(hint);
            int y = 118;
            TextBox user = null;
            if (!_store.IsInitialized)
            {
                card.Controls.Add(new Label { Text = "账号名称", AutoSize = true, Location = new Point(38, y) });
                user = new TextBox { Location = new Point(38, y + 24), Size = new Size(370, 32), MaxLength = 32 };
                card.Controls.Add(user); y += 76;
            }
            card.Controls.Add(new Label { Text = "密码", AutoSize = true, Location = new Point(38, y) });
            TextBox pass = new TextBox { Location = new Point(38, y + 24), Size = new Size(370, 32), UseSystemPasswordChar = true };
            card.Controls.Add(pass); y += 76;
            TextBox confirm = null;
            if (!_store.IsInitialized)
            {
                card.Controls.Add(new Label { Text = "再次输入密码", AutoSize = true, Location = new Point(38, y) });
                confirm = new TextBox { Location = new Point(38, y + 24), Size = new Size(370, 32), UseSystemPasswordChar = true };
                card.Controls.Add(confirm); y += 82;
            }
            Button enter = new Button { Text = _store.IsInitialized ? "解锁 Keymorra" : "创建并进入", Location = new Point(38, card.Height - 68), Size = new Size(370, 44), BackColor = Aqua, ForeColor = Color.FromArgb(7, 52, 60), FlatStyle = FlatStyle.Flat, Font = AppFont.Create(10f, FontStyle.Bold), UseVisualStyleBackColor = false };
            enter.FlatAppearance.BorderSize = 0;
            enter.FlatAppearance.MouseOverBackColor = Color.FromArgb(111, 192, 196);
            enter.FlatAppearance.MouseDownBackColor = Color.FromArgb(95, 170, 175);
            ApplyPill(enter);
            enter.Click += delegate
            {
                try
                {
                    if (_store.IsInitialized)
                    {
                        VaultState state = _store.Load();
                        if (!Security.VerifyPassword(state.Account, pass.Text))
                        {
                            MessageBox.Show(this, "密码不正确。", "Keymorra Desktop", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        _state = state;
                    }
                    else
                    {
                        string username = user.Text.Trim();
                        if (username.Length < 2 || pass.Text.Length < 10)
                        {
                            MessageBox.Show(this, "账号至少 2 个字符，密码至少 10 个字符。", "Keymorra Desktop", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        if (pass.Text != confirm.Text)
                        {
                            MessageBox.Show(this, "两次输入的密码不一致。", "Keymorra Desktop", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        VaultState state = new VaultState { CreatedAtUtc = DateTime.UtcNow.ToString("o"), Account = Security.CreateAccount(username, pass.Text) };
                        PendingState pending = LocalScanner.Scan();
                        ImportCandidates(state, pending);
                        _state = state;
                        _store.Save(state, false);
                        _store.EnsureDailyBackup();
                    }
                    BuildShell(); ShowPage(_page);
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Keymorra Desktop", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            card.Controls.Add(enter);
            card.Resize += delegate { enter.Left = (card.Width - enter.Width) / 2; };
            Controls.Add(card);
            Resize += delegate { card.Left = (ClientSize.Width - card.Width) / 2; card.Top = (ClientSize.Height - card.Height) / 2; };
            pass.Focus();
            AcceptButton = enter;
        }

        private void BuildShell()
        {
            Controls.Clear(); _nav.Clear();
            _side = new Panel { Dock = DockStyle.Left, Width = 210, BackColor = Color.FromArgb(7, 52, 60) };
            Controls.Add(_side);
            _content = new Panel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(52, 32, 34, 32) };
            Controls.Add(_content); _content.BringToFront();
            Label brand = new Label { Text = "Keymorra", ForeColor = Color.FromArgb(133, 206, 209), Font = AppFont.Create(20f, FontStyle.Bold), AutoSize = true, Location = new Point(22, 22) };
            _side.Controls.Add(brand);
            _sideAvatar = new PictureBox { Location = new Point(67, 78), Size = new Size(52, 52), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(223, 243, 243) };
            _side.Controls.Add(_sideAvatar);
            _sideName = new Label { Text = _state.Account.Username, ForeColor = Color.White, AutoSize = false, Width = 160, Height = 22, TextAlign = ContentAlignment.MiddleCenter, Location = new Point(14, 136), AutoEllipsis = true };
            _side.Controls.Add(_sideName);
            AddNav("keys", "API 密钥", 176);
            AddNav("sync", "同步本机", 230);
            AddNav("backups", "备份", 284);
            AddNav("security", "账号与安全", 338);
            AddNav("docs", "说明", 392);
            Button updates = new Button { Text = "更新与作者", ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(7, 52, 60), Location = new Point(12, 446), Size = new Size(164, 42) };
            updates.FlatAppearance.BorderSize = 0;
            updates.Click += delegate { Process.Start(new ProcessStartInfo { FileName = "https://github.com/ZhiyePeng", UseShellExecute = true }); };
            _side.Controls.Add(updates);
            Button theme = new Button { Text = _dark ? "浅色模式" : "深色模式", ForeColor = Color.White, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(16, 76, 86), Size = new Size(152, 38), Anchor = AnchorStyles.Left | AnchorStyles.Bottom };
            theme.FlatAppearance.BorderSize = 0;
            theme.Click += delegate { _dark = !_dark; TextColorUpdate(); BuildShell(); ShowPage(_page); };
            _side.Controls.Add(theme);
            Button lockButton = new Button { Text = "锁定并退出", ForeColor = Color.White, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(16, 76, 86), Size = new Size(152, 38), Anchor = AnchorStyles.Left | AnchorStyles.Bottom };
            lockButton.FlatAppearance.BorderSize = 0;
            lockButton.Click += delegate { _store.Save(_state, false); ShowAuthentication(); };
            _side.Controls.Add(lockButton);
            _tips.SetToolTip(theme, _dark ? "切换到浅色模式" : "切换到深色模式");
            _tips.SetToolTip(updates, "更新与作者 · GitHub");
            _tips.SetToolTip(lockButton, "锁定并返回登录界面");
            EventHandler placeBottom = delegate
            {
                theme.Location = new Point(18, Math.Max(500, _side.ClientSize.Height - 110));
                lockButton.Location = new Point(18, Math.Max(546, _side.ClientSize.Height - 64));
            };
            _side.Resize += placeBottom;
            placeBottom(null, EventArgs.Empty);
            RenderAvatar();
        }

        private void TextColorUpdate() { BackColor = Bg; }

        private void AddNav(string key, string text, int top)
        {
            Button button = new Button { Text = text, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(7, 52, 60), Location = new Point(12, top), Size = new Size(164, 42) };
            button.FlatAppearance.BorderSize = 0;
            button.Click += delegate { ShowPage(key); };
            _side.Controls.Add(button); _nav[key] = button;
        }

        private void ShowPage(string key)
        {
            _page = key;
            _content.Controls.Clear();
            foreach (KeyValuePair<string, Button> pair in _nav) pair.Value.BackColor = pair.Key == key ? Aqua : Color.FromArgb(7, 52, 60);
            foreach (KeyValuePair<string, Button> pair in _nav) pair.Value.ForeColor = pair.Key == key ? Color.FromArgb(7, 52, 60) : Color.White;
            if (key == "keys") BuildKeys();
            else if (key == "sync") BuildSync();
            else if (key == "backups") BuildBackups();
            else if (key == "security") BuildSecurity();
            else BuildDocs();
        }

        private Label Heading(string text)
        {
            return new Label { Text = text, ForeColor = TextColor, Font = AppFont.Create(21f, FontStyle.Bold), AutoSize = true, Location = new Point(0, 0) };
        }

        private Button ActionButton(string text, int x, int y, int width = 116)
        {
            Button button = new Button { Text = text, Location = new Point(x, y), Size = new Size(width, 42), BackColor = Aqua, ForeColor = Color.FromArgb(7, 52, 60), FlatStyle = FlatStyle.Flat, Font = AppFont.Create(9.5f, FontStyle.Bold), Cursor = Cursors.Hand };
            button.FlatAppearance.BorderSize = 0;
            ApplyPill(button);
            return button;
        }

        private static void ApplyPill(Button button)
        {
            EventHandler update = delegate
            {
                using (GraphicsPath path = new GraphicsPath())
                {
                    int radius = Math.Max(10, button.Height);
                    Rectangle bounds = new Rectangle(0, 0, button.Width - 1, button.Height - 1);
                    path.AddArc(bounds.X, bounds.Y, radius, radius, 180, 90);
                    path.AddArc(bounds.Right - radius, bounds.Y, radius, radius, 270, 90);
                    path.AddArc(bounds.Right - radius, bounds.Bottom - radius, radius, radius, 0, 90);
                    path.AddArc(bounds.X, bounds.Bottom - radius, radius, radius, 90, 90);
                    path.CloseFigure();
                    button.Region = new Region(path);
                }
            };
            button.HandleCreated += update;
            button.Resize += update;
            update(button, EventArgs.Empty);
        }

        private DataGridView Grid()
        {
            DataGridView grid = new DataGridView
            {
                AllowUserToAddRows = false, AllowUserToDeleteRows = false, ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
                RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Surface, BorderStyle = BorderStyle.FixedSingle, GridColor = Border
            };
            grid.DefaultCellStyle.BackColor = Surface; grid.DefaultCellStyle.ForeColor = TextColor;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(133, 206, 209); grid.DefaultCellStyle.SelectionForeColor = Color.FromArgb(7, 52, 60);
            grid.RowTemplate.Height = 42;
            grid.ColumnHeadersHeight = 42;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersDefaultCellStyle.BackColor = _dark ? Color.FromArgb(13, 57, 65) : Color.FromArgb(239, 248, 246);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = TextColor;
            grid.EnableHeadersVisualStyles = false;
            return grid;
        }

        private void BuildKeys()
        {
            _content.Controls.Add(Heading("API 密钥"));
            Button add = ActionButton("添加密钥", _content.Width - 145, 0);
            add.Anchor = AnchorStyles.Top | AnchorStyles.Right; add.Click += delegate { EditEntry(null); };
            _content.Controls.Add(add);
            TextBox search = new TextBox { Location = new Point(0, 74), Width = 370 };
            ComboBox provider = new ComboBox { Location = new Point(388, 74), Width = 170, DropDownStyle = ComboBoxStyle.DropDownList };
            provider.Items.Add("全部"); provider.SelectedIndex = 0;
            foreach (string p in _state.Entries.Select(delegate(ApiEntry e) { return e.Provider; }).Where(delegate(string p) { return !String.IsNullOrEmpty(p); }).Distinct().OrderBy(delegate(string p) { return p; })) provider.Items.Add(p);
            _content.Controls.Add(search); _content.Controls.Add(provider);
            DataGridView grid = Grid(); grid.Location = new Point(0, 132); grid.Size = new Size(_content.Width - 8, _content.Height - 222); grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            grid.CellMouseDown += delegate(object sender, DataGridViewCellMouseEventArgs e)
            {
                if (e.RowIndex < 0) return;
                grid.ClearSelection();
                grid.Rows[e.RowIndex].Selected = true;
                grid.CurrentCell = grid.Rows[e.RowIndex].Cells[0];
            };
            grid.Columns.Add("name", "名称"); grid.Columns.Add("provider", "服务"); grid.Columns.Add("key", "密钥"); grid.Columns.Add("source", "来源"); grid.Columns.Add("updated", "更新时间");
            grid.Columns[2].FillWeight = 110; grid.Columns[3].FillWeight = 130;
            _content.Controls.Add(grid);
            EventHandler rebuild = delegate
            {
                grid.Rows.Clear();
                string q = search.Text.Trim().ToLowerInvariant(), selected = Convert.ToString(provider.SelectedItem);
                foreach (ApiEntry entry in _state.Entries.OrderBy(delegate(ApiEntry e) { return e.Name; }))
                {
                    if (selected != "全部" && entry.Provider != selected) continue;
                    if (q.Length > 0 && (entry.Name + " " + entry.Provider + " " + entry.Source + " " + entry.Notes).ToLowerInvariant().IndexOf(q) < 0) continue;
                    string masked = entry.Key.Length <= 4 ? new String('•', entry.Key.Length) : "•••••••• " + entry.Key.Substring(entry.Key.Length - 4);
                    int index = grid.Rows.Add(entry.Name, entry.Provider, masked, entry.Source, DateTimeOffset.Parse(entry.UpdatedAtUtc).LocalDateTime.ToString("yyyy-MM-dd HH:mm"));
                    grid.Rows[index].Tag = entry;
                }
            };
            search.TextChanged += rebuild; provider.SelectedIndexChanged += rebuild; rebuild(null, EventArgs.Empty);
            Func<ApiEntry> selectedEntry = delegate { return grid.SelectedRows.Count == 0 ? null : grid.SelectedRows[0].Tag as ApiEntry; };
            int bottom = _content.Height - 64;
            Button view = ActionButton("查看", 0, bottom); Button copy = ActionButton("复制", 132, bottom); Button qr = ActionButton("二维码", 264, bottom); Button edit = ActionButton("编辑", 396, bottom); Button delete = ActionButton("删除", 528, bottom);
            delete.BackColor = Color.FromArgb(184, 78, 80); delete.ForeColor = Color.White;
            foreach (Button b in new Button[] { view, copy, qr, edit, delete }) b.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            Button refresh = ActionButton("刷新", 660, bottom, 100); refresh.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            view.Click += delegate { ApiEntry e = selectedEntry(); if (e != null) ShowSecret(e); };
            copy.Click += delegate { ApiEntry e = selectedEntry(); if (e != null) { Clipboard.SetText(e.Key); Status("已复制密钥。"); } };
            qr.Click += delegate { ApiEntry e = selectedEntry(); if (e != null) ShowQr(e); };
            edit.Click += delegate { ApiEntry e = selectedEntry(); if (e != null) EditEntry(e); };
            delete.Click += delegate
            {
                ApiEntry e = selectedEntry();
                if (e == null) { MessageBox.Show(this, "请先在表格中选中一条 API 密钥。", "Keymorra Desktop", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (MessageBox.Show(this, "删除“" + e.Name + "”？", "Keymorra Desktop", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                _state.Entries.Remove(e); _store.Save(_state, true); rebuild(null, EventArgs.Empty);
            };
            refresh.Click += delegate { _state = _store.Load(); rebuild(null, EventArgs.Empty); };
            _content.Controls.AddRange(new Control[] { view, copy, qr, edit, delete, refresh });
        }

        private void Status(string message) { ToolStripDropDown popup = new ToolStripDropDown(); popup.Items.Add(new ToolStripMenuItem(message)); popup.Show(Cursor.Position); Timer t = new Timer { Interval = 1800 }; t.Tick += delegate { t.Stop(); popup.Close(); t.Dispose(); }; t.Start(); }
        private void ShowSecret(ApiEntry entry) { Form form = new Form { Text = entry.Name, ClientSize = new Size(520, 180), StartPosition = FormStartPosition.CenterParent, BackColor = Surface, ForeColor = TextColor }; TextBox box = new TextBox { Text = entry.Key, ReadOnly = true, Multiline = true, Dock = DockStyle.Fill, Font = new Font("Consolas", 11f) }; form.Controls.Add(box); form.ShowDialog(this); }
        private void ShowQr(ApiEntry entry) { try { QrShareInfo share = _qr.Create(entry.Key, entry.Name, entry.Provider, entry.Notes); string script; using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("KeymorraDesktop.qrcode.js")) using (StreamReader reader = new StreamReader(stream, Encoding.UTF8)) script = reader.ReadToEnd(); new QrForm(share.Url, script).ShowDialog(this); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "Keymorra Desktop", MessageBoxButtons.OK, MessageBoxIcon.Error); } }
        private void EditEntry(ApiEntry entry)
        {
            using (EntryDialog dialog = new EntryDialog(entry, Surface, TextColor))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                ApiEntry target = entry;
                string now = DateTime.UtcNow.ToString("o");
                if (target == null) { target = new ApiEntry { Id = Security.NewId(), CreatedAtUtc = now, Source = "手动添加" }; _state.Entries.Add(target); }
                target.Name = dialog.EntryName; target.Provider = dialog.Provider; if (dialog.KeyText.Length > 0) target.Key = dialog.KeyText; target.Notes = dialog.Notes; target.Fingerprint = Security.Fingerprint(target.Key); target.UpdatedAtUtc = now;
                _store.Save(_state, true); ShowPage("keys");
            }
        }

        private void BuildSync()
        {
            _content.Controls.Add(Heading("同步本机")); Button scan = ActionButton("扫描并导入", 0, 64, 130); _content.Controls.Add(scan);
            Label result = new Label { Location = new Point(0, 120), Size = new Size(700, 100), ForeColor = Muted, Text = "扫描用户与系统环境变量和常见配置文件。" }; _content.Controls.Add(result);
            scan.Click += delegate { PendingState pending = LocalScanner.Scan(); int imported = ImportCandidates(_state, pending); _store.Save(_state, true); result.Text = "发现 " + pending.Candidates.Count + " 项，新增导入 " + imported + " 项。"; };
        }

        private static int ImportCandidates(VaultState state, PendingState pending)
        {
            HashSet<string> existing = new HashSet<string>(state.Entries.Select(delegate(ApiEntry e) { return String.IsNullOrEmpty(e.Fingerprint) ? Security.Fingerprint(e.Key) : e.Fingerprint; }), StringComparer.OrdinalIgnoreCase);
            int imported = 0; string now = DateTime.UtcNow.ToString("o");
            foreach (ImportCandidate c in pending.Candidates)
            {
                string fp = String.IsNullOrEmpty(c.Fingerprint) ? Security.Fingerprint(c.Key) : c.Fingerprint;
                if (existing.Contains(fp)) continue;
                state.Entries.Add(new ApiEntry { Id = Security.NewId(), Name = c.Name, Provider = c.Provider, Key = c.Key, Source = c.Source, Notes = c.Notes, Fingerprint = fp, CreatedAtUtc = now, UpdatedAtUtc = now });
                existing.Add(fp); imported++;
            }
            return imported;
        }

        private void BuildBackups()
        {
            _content.Controls.Add(Heading("备份"));
            TextBox dir = new TextBox { Location = new Point(0, 70), Width = 620, Text = _store.BackupDirectory };
            Button apply = ActionButton("应用目录", 0, 126); Button def = ActionButton("恢复默认", 132, 126); Button create = ActionButton("立即备份", 264, 126);
            Button import = ActionButton("导入备份", 396, 126); Button remove = ActionButton("删除选中", 528, 126);
            remove.BackColor = Color.FromArgb(184, 78, 80); remove.ForeColor = Color.White;
            _content.Controls.AddRange(new Control[] { dir, apply, def, create, import, remove });
            apply.Click += delegate { try { _store.SetBackupDirectory(dir.Text); ShowPage("backups"); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } };
            def.Click += delegate { _store.SetBackupDirectory(_store.DefaultBackupDirectory); ShowPage("backups"); };
            create.Click += delegate { _store.CreateManualBackup(); ShowPage("backups"); };
            import.Click += delegate { using (OpenFileDialog d = new OpenFileDialog { Filter = "Keymorra 备份 (*.avlt)|*.avlt" }) if (d.ShowDialog(this) == DialogResult.OK) try { _store.ImportBackup(File.ReadAllBytes(d.FileName)); ShowPage("backups"); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } };
            DataGridView grid = Grid(); grid.Location = new Point(0, 184); grid.Size = new Size(_content.Width - 8, _content.Height - 252); grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            grid.ReadOnly = false;
            grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "select", HeaderText = "", Width = 36, FillWeight = 20 });
            grid.Columns[0].ReadOnly = false;
            grid.Columns.Add("name", "文件"); grid.Columns.Add("kind", "类型"); grid.Columns.Add("time", "时间"); grid.Columns.Add("size", "大小"); grid.Columns.Add("status", "状态");
            for (int column = 1; column < grid.Columns.Count; column++) grid.Columns[column].ReadOnly = true;
            grid.CellMouseDown += delegate(object sender, DataGridViewCellMouseEventArgs e)
            {
                if (e.RowIndex < 0) return;
                if (e.ColumnIndex != 0) grid.CurrentCell = grid.Rows[e.RowIndex].Cells[e.ColumnIndex];
            };
            foreach (BackupItem item in _store.ListBackups())
            {
                int i = grid.Rows.Add(false, item.FileName, item.Kind, DateTimeOffset.Parse(item.CreatedAtUtc).LocalDateTime.ToString("yyyy-MM-dd HH:mm"), (item.Size / 1024.0).ToString("0.0") + " KB", item.Valid ? "可用" : "无法读取");
                grid.Rows[i].Tag = item;
            }
            _content.Controls.Add(grid);
            remove.Click += delegate
            {
                grid.EndEdit();
                List<string> names = new List<string>();
                foreach (DataGridViewRow row in grid.Rows) if (Convert.ToBoolean(row.Cells[0].Value)) names.Add(((BackupItem)row.Tag).FileName);
                if (names.Count == 0) { MessageBox.Show(this, "请先勾选要删除的备份。", "Keymorra Desktop", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (MessageBox.Show(this, "删除选中的 " + names.Count + " 份备份？", "Keymorra Desktop", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                _store.DeleteBackups(names.ToArray()); ShowPage("backups");
            };
            Button restore = ActionButton("恢复选中", 0, _content.Height - 58, 132); restore.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            restore.Click += delegate
            {
                if (grid.SelectedRows.Count == 0) return; BackupItem item = grid.SelectedRows[0].Tag as BackupItem; if (item == null || !item.Valid) return;
                if (MessageBox.Show(this, "恢复这份备份？当前数据会回退到备份状态。", "Keymorra Desktop", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                try { _state = _store.RestoreBackup(item.FileName); _store.Save(_state, false); ShowPage("keys"); } catch (Exception ex) { MessageBox.Show(this, ex.Message); }
            };
            Button download = ActionButton("下载选中", 144, _content.Height - 58, 132); download.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            download.Click += delegate { if (grid.SelectedRows.Count == 0) return; BackupItem item = grid.SelectedRows[0].Tag as BackupItem; if (item == null) return; using (SaveFileDialog d = new SaveFileDialog { FileName = item.FileName, Filter = "Keymorra 备份 (*.avlt)|*.avlt" }) if (d.ShowDialog(this) == DialogResult.OK) File.WriteAllBytes(d.FileName, _store.ReadBackup(item.FileName)); };
            _content.Controls.Add(restore); _content.Controls.Add(download);
        }

        private void BuildSecurity()
        {
            _content.Controls.Add(Heading("账号与安全"));
            Label userLabel = new Label { Text = "用户名", Location = new Point(0, 70), AutoSize = true, ForeColor = Muted };
            TextBox user = new TextBox { Text = _state.Account.Username, Location = new Point(0, 96), Width = 260 }; Button saveUser = ActionButton("保存用户名", 270, 92, 110);
            _content.Controls.AddRange(new Control[] { userLabel, user, saveUser });
            saveUser.Click += delegate { string value = user.Text.Trim(); if (value.Length < 2) return; _state.Account.Username = value; _store.Save(_state, true); _sideName.Text = value; Status("用户名已更新。"); };
            PictureBox avatar = new PictureBox { Location = new Point(430, 70), Size = new Size(86, 86), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(223, 243, 243), BorderStyle = BorderStyle.FixedSingle };
            Button upload = ActionButton("上传头像", 530, 72, 100); Button reset = ActionButton("恢复默认", 640, 72, 100);
            _content.Controls.AddRange(new Control[] { avatar, upload, reset }); LoadAvatar(avatar);
            upload.Click += delegate { using (OpenFileDialog d = new OpenFileDialog { Filter = "图片|*.png;*.jpg;*.jpeg;*.webp" }) if (d.ShowDialog(this) == DialogResult.OK) try { _state.Account.AvatarDataUrl = AvatarData(d.FileName); _store.Save(_state, true); LoadAvatar(avatar); RenderAvatar(); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } };
            reset.Click += delegate { _state.Account.AvatarDataUrl = ""; _store.Save(_state, true); LoadAvatar(avatar); RenderAvatar(); };
            Label passLabel = new Label { Text = "修改密码", Location = new Point(0, 200), AutoSize = true, ForeColor = TextColor, Font = AppFont.Create(12f, FontStyle.Bold) }; _content.Controls.Add(passLabel);
            Label oldLabel = new Label { Text = "当前密码", Location = new Point(0, 224), AutoSize = true, ForeColor = Muted };
            Label newLabel = new Label { Text = "新密码", Location = new Point(0, 286), AutoSize = true, ForeColor = Muted };
            Label confirmLabel = new Label { Text = "再次输入新密码", Location = new Point(0, 348), AutoSize = true, ForeColor = Muted };
            TextBox oldPass = new TextBox { Location = new Point(0, 246), Width = 260, UseSystemPasswordChar = true };
            TextBox newPass = new TextBox { Location = new Point(0, 308), Width = 260, UseSystemPasswordChar = true };
            TextBox confirm = new TextBox { Location = new Point(0, 370), Width = 260, UseSystemPasswordChar = true };
            Button change = ActionButton("更新密码", 270, 408, 110); _content.Controls.AddRange(new Control[] { oldLabel, newLabel, confirmLabel, oldPass, newPass, confirm, change });
            change.Click += delegate
            {
                if (!Security.VerifyPassword(_state.Account, oldPass.Text)) { MessageBox.Show(this, "当前密码不正确。"); return; }
                if (newPass.Text.Length < 10 || newPass.Text != confirm.Text) { MessageBox.Show(this, "新密码至少 10 个字符，且两次输入一致。"); return; }
                string avatarData = _state.Account.AvatarDataUrl; _state.Account = Security.CreateAccount(_state.Account.Username, newPass.Text); _state.Account.AvatarDataUrl = avatarData; _store.Save(_state, true); oldPass.Clear(); newPass.Clear(); confirm.Clear(); Status("密码已更新。");
            };
        }

        private string AvatarData(string file)
        {
            using (Image source = Image.FromFile(file))
            using (Bitmap target = new Bitmap(180, 180))
            using (Graphics g = Graphics.FromImage(target))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                int side = Math.Min(source.Width, source.Height);
                g.DrawImage(source, new Rectangle(0, 0, 180, 180), new Rectangle((source.Width - side) / 2, (source.Height - side) / 2, side, side), GraphicsUnit.Pixel);
                using (MemoryStream memory = new MemoryStream()) { target.Save(memory, System.Drawing.Imaging.ImageFormat.Jpeg); return "data:image/jpeg;base64," + Convert.ToBase64String(memory.ToArray()); }
            }
        }

        private void LoadAvatar(PictureBox box)
        {
            try
            {
                if (!String.IsNullOrEmpty(_state.Account.AvatarDataUrl) && _state.Account.AvatarDataUrl.Contains(","))
                {
                    using (MemoryStream memory = new MemoryStream(Convert.FromBase64String(_state.Account.AvatarDataUrl.Substring(_state.Account.AvatarDataUrl.IndexOf(',') + 1))))
                    using (Image image = Image.FromStream(memory)) box.Image = new Bitmap(image);
                }
                else box.Image = null;
            }
            catch { box.Image = null; }
        }

        private void RenderAvatar()
        {
            _sideAvatar.Image = null;
            try
            {
                if (!String.IsNullOrEmpty(_state.Account.AvatarDataUrl) && _state.Account.AvatarDataUrl.Contains(","))
                    using (MemoryStream memory = new MemoryStream(Convert.FromBase64String(_state.Account.AvatarDataUrl.Substring(_state.Account.AvatarDataUrl.IndexOf(',') + 1))))
                    using (Image image = Image.FromStream(memory)) _sideAvatar.Image = new Bitmap(image);
            }
            catch { }
        }

        private void BuildDocs()
        {
            _content.Controls.Add(Heading("说明"));
            TextBox docs = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                BackColor = Bg, ForeColor = TextColor, Font = AppFont.Create(10f),
                Location = new Point(0, 68), Size = new Size(_content.Width - 20, _content.Height - 90),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Text = "Keymorra Desktop 是本机 API Key 管理工具。\r\n\r\n" +
                       "主要功能：\r\n" +
                       "• 密码登录与密码修改\r\n" +
                       "• API 密钥新增、查看、复制、编辑、删除\r\n" +
                       "• 环境变量与常见配置文件扫描导入\r\n" +
                       "• 二维码限时一次性分享\r\n" +
                       "• 自动、每日、手动备份与恢复\r\n" +
                       "• 自定义备份目录、外部备份导入、单份及批量删除\r\n" +
                       "• 用户名修改、头像上传和默认头像\r\n" +
                       "• 浅色与深色模式\r\n" +
                       "• 本机加密存储，不依赖网页服务\r\n\r\n" +
                       "数据保存在安装时选择的数据目录中。微信扫码分享仅在本地子网有效，随机令牌 5 分钟后过期，首次读取后作废。"
            };
            _content.Controls.Add(docs);
        }
    }

    internal static class DesktopProgram
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"KeymorraDesktop\Data");
            string config = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "install.config");
            try
            {
                if (File.Exists(config))
                {
                    foreach (string line in File.ReadAllLines(config))
                    {
                        if (line.StartsWith("DataDirectory=", StringComparison.OrdinalIgnoreCase))
                            dataDirectory = line.Substring("DataDirectory=".Length).Trim();
                    }
                }
            }
            catch { }
            Directory.CreateDirectory(dataDirectory);
            Log.FilePath = Path.Combine(dataDirectory, "keymorra-desktop.log");
            Application.Run(new MainForm(new VaultStore(dataDirectory)));
        }
    }
}
