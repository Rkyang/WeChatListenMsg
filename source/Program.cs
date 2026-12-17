using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    internal static void Main()
    {
        Logger.Info("start version=" + ReleaseVersion.Number);
        bool created;
        using (var single = new Mutex(true, @"Local\listenMsg.v1", out created))
        {
            if (!created)
            {
                MessageBox.Show("listenMsg 已运行。请在任务栏通知区域打开设置。", "listenMsg");
                return;
            }

            if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4))) Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { Application.Run(new GuardForm()); }
            catch (Win32Exception error)
            {
                Logger.Error("startup win32 failure", error);
                MessageBox.Show("无法启动键鼠保护。\n" + error.Message, "listenMsg", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception error)
            {
                Logger.Error("startup failure", error);
                MessageBox.Show("程序启动失败。\n" + error, "listenMsg", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

}

internal sealed class GuardForm : Form
{
    private readonly Rules rules = new Rules();
    private readonly ListView entries = new ListView();
    private readonly TextBox filterName = new TextBox();
    private readonly ComboBox filterRule = new ComboBox();
    private readonly ComboBox filterWeChat = new ComboBox();
    private readonly Label status = new Label();
    private readonly CheckBox strict = new CheckBox();
    private readonly ComboBox sendShortcut = new ComboBox();
    private readonly Button enroll = new Button();
    private readonly Button remove = new Button();
    private readonly Button editRule = new Button();
    private readonly Button refreshRule = new Button();
    private readonly Button hide = new Button();
    private readonly Button remarkWeChat = new Button();
    private readonly Button bindWeChat = new Button();
    private readonly NotifyIcon tray;
    private readonly ToolStripMenuItem switching;
    private readonly System.Windows.Forms.Timer watcher;
    private readonly Native.Hook keyboardProc, mouseProc;
    private IntPtr keyboardHook, mouseHook;
    private IntPtr inspectedWindow, searchWindow;
    private bool inspectedIsWeChat;
    private ChatView latest;
    private ChatView heldClick;
    private bool exitRequested, active, heldReturn, working, enrolling, populating, refreshing;
    private int inputVersion;
    private readonly System.Collections.Generic.Dictionary<string, Bitmap> titleThumbnails =
        new System.Collections.Generic.Dictionary<string, Bitmap>();

    private sealed class FilterOption
    {
        internal readonly string Value;
        internal readonly string Text;
        internal FilterOption(string value, string text) { Value = value; Text = text; }
        public override string ToString() { return Text; }
    }

    internal GuardForm()
    {
        DisplayLayout.Configure(this);
        Text = "listenMsg " + ReleaseVersion.Number + " · 微信防误发";
        Font = new Font("Microsoft YaHei UI", 10F);
        BackColor = Color.FromArgb(246, 249, 252);
        ForeColor = Color.FromArgb(38, 54, 69);
        ClientSize = new Size(1210, 690);
        MinimumSize = new Size(350, 280);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = SystemIcons.Shield;

        var root = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 6, Dock = DockStyle.Fill, Padding = new Padding(18, 16, 18, 12)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var banner = new TableLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = Color.FromArgb(231, 243, 248), Padding = new Padding(12, 6, 12, 6)
        };
        banner.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        banner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var brand = new PictureBox { Size = new Size(44, 44), Anchor = AnchorStyles.Left, BackColor = Color.Transparent };
        brand.Paint += delegate(object sender, PaintEventArgs args)
        {
            var graphics = args.Graphics;
            graphics.ScaleTransform(brand.ClientSize.Width / 44f, brand.ClientSize.Height / 44f);
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var outline = new Pen(Color.FromArgb(39, 127, 148), 2.2F))
            using (var fill = new SolidBrush(Color.FromArgb(37, 160, 135)))
            {
                using (var shape = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    shape.AddArc(5, 6, 12, 12, 180, 90);
                    shape.AddArc(27, 6, 12, 12, 270, 90);
                    shape.AddArc(27, 19, 12, 12, 0, 90);
                    shape.AddLine(27, 31, 20, 37);
                    shape.AddLine(20, 37, 19, 31);
                    shape.AddArc(5, 19, 12, 12, 90, 90);
                    shape.CloseFigure();
                    graphics.DrawPath(outline, shape);
                }
                graphics.FillEllipse(fill, 14, 17, 4, 4);
                graphics.FillEllipse(fill, 22, 17, 4, 4);
                graphics.FillEllipse(fill, 30, 17, 4, 4);
            }
        };
        var heading = new Label
        {
            Text = "微信防误发", Font = new Font(Font.FontFamily, 15F, FontStyle.Bold),
            ForeColor = Color.FromArgb(32, 67, 83), AutoSize = true, Anchor = AnchorStyles.Left
        };
        banner.Controls.Add(brand, 0, 0);
        banner.Controls.Add(heading, 1, 0);

        var strictCard = new TableLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12, 6, 12, 6),
            Margin = new Padding(0, 6, 0, 4), BorderStyle = BorderStyle.FixedSingle, ColumnCount = 4, RowCount = 1
        };
        strictCard.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        strictCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        strictCard.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        strictCard.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        strict.Text = "严格模式";
        strict.Font = new Font(Font.FontFamily, 10F, FontStyle.Bold);
        strict.ForeColor = Color.FromArgb(35, 48, 61);
        strict.Anchor = AnchorStyles.Left;
        strict.AutoSize = true;
        strict.CheckedChanged += delegate
        {
            if (populating) return;
            rules.Strict = strict.Checked;
            if (!SaveRules())
            {
                rules.Strict = !strict.Checked;
                RefreshEntries();
            }
        };
        var strictHelp = new Label
        {
            Text = "白名单以外的会话，发送前都会弹出确认。",
            ForeColor = Color.FromArgb(102, 117, 130), Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
        };
        var shortcutLabel = FilterLabel("发送快捷键");
        shortcutLabel.AutoSize = true;
        ConfigureFilterCombo(sendShortcut);
        sendShortcut.AccessibleName = shortcutLabel.Text;
        sendShortcut.Dock = DockStyle.None;
        sendShortcut.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        sendShortcut.Margin = new Padding(6, 0, 0, 0);
        sendShortcut.MinimumSize = new Size(126, 0);
        sendShortcut.Items.AddRange(new object[] { "Enter", "Ctrl+Enter" });
        strictCard.Controls.Add(strict, 0, 0);
        strictCard.Controls.Add(strictHelp, 1, 0);
        strictCard.Controls.Add(shortcutLabel, 2, 0);
        strictCard.Controls.Add(sendShortcut, 3, 0);

        var searchLayout = new TableLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2,
            BackColor = Color.White, Margin = new Padding(0, 4, 0, 5),
            Padding = new Padding(12, 7, 12, 8), BorderStyle = BorderStyle.FixedSingle
        };
        searchLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 39));
        searchLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27));
        searchLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        searchLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        searchLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        searchLayout.Controls.Add(FilterLabel("会话备注"), 0, 0);
        searchLayout.Controls.Add(FilterLabel("发送规则"), 1, 0);
        searchLayout.Controls.Add(FilterLabel("微信标识"), 2, 0);
        ConfigureFilterText();
        ConfigureFilterCombo(filterRule);
        ConfigureFilterCombo(filterWeChat);
        filterRule.Items.AddRange(new object[]
        {
            new FilterOption("", "全部规则"),
            new FilterOption("allow", "白名单 · 直接发送"),
            new FilterOption("confirm", "灰名单 · 提醒确认")
        });
        filterRule.SelectedIndex = 0;
        searchLayout.Controls.Add(filterName, 0, 1);
        searchLayout.Controls.Add(filterRule, 1, 1);
        searchLayout.Controls.Add(filterWeChat, 2, 1);
        filterName.TextChanged += delegate { RefreshEntries(); };
        filterRule.SelectedIndexChanged += delegate { RefreshEntries(); };
        filterWeChat.SelectedIndexChanged += delegate { RefreshEntries(); };

        entries.Dock = DockStyle.Fill;
        entries.View = View.Details;
        entries.FullRowSelect = true;
        entries.MultiSelect = false;
        entries.BorderStyle = BorderStyle.FixedSingle;
        entries.GridLines = true;
        entries.OwnerDraw = true;
        entries.BackColor = Color.White;
        entries.ForeColor = Color.FromArgb(35, 48, 61);
        entries.Font = new Font(Font.FontFamily, 10F);
        entries.HideSelection = false;
        entries.SmallImageList = new ImageList { ImageSize = new Size(1, 34), ColorDepth = ColorDepth.Depth32Bit };
        entries.Columns.Add("会话备注", 190);
        entries.Columns.Add("发送规则", 160);
        entries.Columns.Add("创建时间", 165);
        entries.Columns.Add("微信唯一标识", 220);
        entries.Columns.Add("会话类型", 100);
        entries.Columns.Add("自动识别的标题", 250);
        entries.DrawColumnHeader += DrawColumnHeader;
        entries.DrawSubItem += DrawEntrySubItem;
        entries.Resize += delegate { ResizeColumns(); };
        entries.FontChanged += delegate { ResizeColumns(); };
        Load += delegate { ResizeColumns(); };
        DpiChanged += delegate { BeginInvoke(new Action(ResizeColumns)); };
        entries.SelectedIndexChanged += delegate { UpdateRuleButtons(); };
        entries.DoubleClick += delegate { EditSelected(); };

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight,
            BackColor = Color.White, Padding = new Padding(12, 8, 12, 8),
            Margin = new Padding(0, 6, 0, 4), BorderStyle = BorderStyle.FixedSingle
        };
        enroll.Text = "添加当前会话";
        StyleButton(enroll, true);
        enroll.Click += async delegate { await Enroll(); };
        remove.Text = "移除规则";
        StyleButton(remove, false);
        remove.Click += delegate { RemoveSelected(); };
        editRule.Text = "修改规则";
        StyleButton(editRule, false);
        editRule.Click += delegate { EditSelected(); };
        refreshRule.Text = "重新识别会话";
        StyleButton(refreshRule, false);
        refreshRule.Click += async delegate
        {
            if (entries.SelectedItems.Count == 1)
                await Enroll((Rules.Entry)entries.SelectedItems[0].Tag);
        };
        hide.Text = "收起到托盘";
        StyleButton(hide, false);
        hide.Click += delegate { Hide(); };
        remarkWeChat.Text = "备注微信";
        StyleButton(remarkWeChat, false);
        remarkWeChat.Click += delegate { EditWeChatRemark(); };
        bindWeChat.Text = "绑定微信窗口";
        StyleButton(bindWeChat, false);
        bindWeChat.Click += async delegate { await BindCurrentWindow(); };
        buttons.Controls.AddRange(new Control[] { enroll, editRule, refreshRule, remove, bindWeChat, remarkWeChat, hide });
        status.Dock = DockStyle.Fill;
        status.AutoSize = true;
        status.Margin = new Padding(3, 5, 3, 2);
        status.TextAlign = ContentAlignment.MiddleLeft;
        status.ForeColor = Color.FromArgb(77, 101, 115);
        root.Controls.Add(banner, 0, 0);
        root.Controls.Add(strictCard, 0, 1);
        root.Controls.Add(searchLayout, 0, 2);
        root.Controls.Add(entries, 0, 3);
        root.Controls.Add(buttons, 0, 4);
        root.Controls.Add(status, 0, 5);
        DisplayLayout.Attach(this, root, 440, entries);

        var menu = new ContextMenuStrip();
        menu.Items.Add("打开设置", null, delegate { ShowSettings(); });
        switching = new ToolStripMenuItem("暂停保护", null, delegate { SetActive(!active); });
        menu.Items.Add(switching);
        menu.Items.Add("退出", null, delegate { exitRequested = true; Close(); });
        tray = new NotifyIcon { Text = "listenMsg · 微信发送确认", Icon = SystemIcons.Shield, ContextMenuStrip = menu };
        tray.DoubleClick += delegate { ShowSettings(); };

        try { rules.Load(); }
        catch (Exception error)
        {
            rules.Strict = true;
            rules.Entries.Clear();
            MessageBox.Show("名单配置无法读取，已使用严格模式。\n" + error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        Logger.Info("rules loaded strict=" + rules.Strict + " shortcut=" + (rules.SendWithControl ? "Ctrl+Enter" : "Enter")
            + " entries=" + rules.Entries.Count + " accounts=" + rules.WeChats.Count);
        sendShortcut.SelectedIndex = rules.SendWithControl ? 1 : 0;
        sendShortcut.SelectedIndexChanged += delegate
        {
            bool previous = rules.SendWithControl;
            bool selected = sendShortcut.SelectedIndex == 1;
            if (sendShortcut.SelectedIndex < 0 || selected == previous) return;
            rules.SendWithControl = selected;
            if (!SaveRules())
            {
                rules.SendWithControl = previous;
                sendShortcut.SelectedIndex = previous ? 1 : 0;
            }
        };
        RefreshEntries();
        RefreshWeChatFilter();
        keyboardProc = KeyboardEvent;
        mouseProc = MouseEvent;
        var executable = Native.GetModuleHandle(null);
        keyboardHook = Native.SetWindowsHookEx(13, keyboardProc, executable, 0);
        if (keyboardHook == IntPtr.Zero) throw new Win32Exception();
        mouseHook = Native.SetWindowsHookEx(14, mouseProc, executable, 0);
        if (mouseHook == IntPtr.Zero)
        {
            var error = new Win32Exception();
            Native.UnhookWindowsHookEx(keyboardHook);
            throw error;
        }

        tray.Visible = true;
        watcher = new System.Windows.Forms.Timer { Interval = 130 };
        watcher.Tick += delegate { ReadForeground(); };
        watcher.Start();
        SetActive(true);
    }

    private static Label FilterLabel(string text)
    {
        return new Label
        {
            Text = text, AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.FromArgb(71, 91, 106), Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold)
        };
    }

    private static void ConfigureFilterCombo(ComboBox combo)
    {
        combo.Dock = DockStyle.Fill;
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
        combo.FlatStyle = FlatStyle.Flat;
        combo.BackColor = Color.White;
        combo.ForeColor = Color.FromArgb(38, 54, 69);
        combo.Font = new Font("Microsoft YaHei UI", 9.5F);
        combo.Margin = new Padding(0, 1, 12, 2);
    }

    private void ConfigureFilterText()
    {
        filterName.Dock = DockStyle.Fill;
        filterName.BorderStyle = BorderStyle.FixedSingle;
        filterName.BackColor = Color.White;
        filterName.ForeColor = Color.FromArgb(38, 54, 69);
        filterName.Font = new Font("Microsoft YaHei UI", 9.5F);
        filterName.Margin = new Padding(0, 1, 12, 2);
    }

    private void DrawColumnHeader(object sender, DrawListViewColumnHeaderEventArgs args)
    {
        using (var background = new SolidBrush(Color.FromArgb(235, 242, 247)))
        using (var border = new Pen(Color.FromArgb(195, 209, 220)))
        using (var font = new Font(entries.Font, FontStyle.Bold))
        {
            args.Graphics.FillRectangle(background, args.Bounds);
            args.Graphics.DrawRectangle(border, args.Bounds);
            var bounds = args.Bounds;
            bounds.Inflate(-DisplayLayout.Scale(entries, 8), 0);
            TextRenderer.DrawText(args.Graphics, args.Header.Text, font, bounds, Color.FromArgb(49, 73, 91), CellTextFlags);
        }
    }

    private const TextFormatFlags CellTextFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter
        | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
    private const string AllowRuleText = "白名单 · 直接发送";
    private const string ConfirmRuleText = "灰名单 · 提醒确认";

    private void DrawEntrySubItem(object sender, DrawListViewSubItemEventArgs args)
    {
        bool selected = args.Item.Selected;
        var back = selected ? Color.FromArgb(222, 239, 247)
            : args.ItemIndex % 2 == 0 ? Color.White : Color.FromArgb(249, 251, 253);
        using (var background = new SolidBrush(back))
        using (var border = new Pen(Color.FromArgb(224, 232, 238)))
        {
            args.Graphics.FillRectangle(background, args.Bounds);
            args.Graphics.DrawRectangle(border, args.Bounds);
        }

        Rules.Entry entry = args.Item.Tag as Rules.Entry;
        if (entry == null) return;
        var textBounds = args.Bounds;
        int inset = DisplayLayout.Scale(entries, 8);
        textBounds.Inflate(-inset, 0);
        if (textBounds.Width <= 0) return;
        if (args.ColumnIndex == 1)
        {
            bool allow = entry.Allow;
            string ruleText = allow ? AllowRuleText : ConfirmRuleText;
            using (var fill = new SolidBrush(allow ? Color.FromArgb(226, 245, 238) : Color.FromArgb(255, 242, 224)))
            {
                var pill = textBounds;
                int verticalGap = DisplayLayout.Scale(entries, 3);
                pill.Inflate(0, -verticalGap);
                pill.Width = Math.Min(pill.Width, TextRenderer.MeasureText(args.Graphics, ruleText, entries.Font,
                    Size.Empty, TextFormatFlags.NoPadding).Width + inset);
                if (pill.Height > 0)
                {
                    args.Graphics.FillRectangle(fill, pill);
                    TextRenderer.DrawText(args.Graphics, ruleText, entries.Font, pill,
                        allow ? Color.FromArgb(31, 125, 94) : Color.FromArgb(155, 99, 25),
                        CellTextFlags | TextFormatFlags.HorizontalCenter);
                }
            }
            return;
        }

        string value = args.SubItem.Text;
        if (args.ColumnIndex == 5)
        {
            string key = ThumbnailKey(entry);
            Bitmap thumbnail;
            if (titleThumbnails.TryGetValue(key, out thumbnail))
            {
                double scale = Math.Min(1.0, Math.Min((args.Bounds.Height - 4.0) / thumbnail.Height,
                    (double)textBounds.Width / thumbnail.Width));
                int height = (int)(thumbnail.Height * scale);
                int width = (int)(thumbnail.Width * scale);
                if (height > 0 && width > 0)
                    args.Graphics.DrawImage(thumbnail, new Rectangle(textBounds.Left,
                        args.Bounds.Top + (args.Bounds.Height - height) / 2, width, height));
                return;
            }
        }

        Color foreground = selected ? Color.FromArgb(33, 73, 96) : Color.FromArgb(49, 65, 78);
        TextRenderer.DrawText(args.Graphics, value, entries.Font, textBounds, foreground, CellTextFlags);
    }

    private static string ThumbnailKey(Rules.Entry entry)
    {
        return entry.WeChatId + "|" + entry.Signature;
    }

    private void ResizeColumns()
    {
        if (entries.Columns.Count != 6 || !entries.IsHandleCreated) return;
        int rowHeight = Math.Min(256, Math.Max(DisplayLayout.Scale(entries, 32), entries.Font.Height + DisplayLayout.Scale(entries, 10)));
        var rowImages = entries.SmallImageList;
        if (rowImages.ImageSize.Height != rowHeight) rowImages.ImageSize = new Size(1, rowHeight);

        int padding = DisplayLayout.Scale(entries, 24);
        int available = entries.ClientSize.Width - DisplayLayout.Scale(entries, 18);
        using (var graphics = entries.CreateGraphics())
        using (var bold = new Font(entries.Font, FontStyle.Bold))
        {
            string[] samples = { "", ConfirmRuleText, "2026-12-31 23:59:59", "WX-FFFFFFFFFFFF", "待确认", "无标题截图" };
            int[] widths = new int[entries.Columns.Count];
            for (int i = 0; i < widths.Length; i++)
            {
                int header = TextRenderer.MeasureText(graphics, entries.Columns[i].Text, bold).Width;
                int value = TextRenderer.MeasureText(graphics, samples[i], entries.Font).Width;
                widths[i] = Math.Max(header, value) + padding;
            }
            int extra = Math.Max(0, available - widths.Sum());
            widths[0] += extra / 3;
            widths[5] += extra - extra / 3;
            for (int i = 0; i < widths.Length; i++)
                if (entries.Columns[i].Width != widths[i]) entries.Columns[i].Width = widths[i];
        }
    }

    private void RefreshWeChatFilter()
    {
        var selectedOption = filterWeChat.SelectedItem as FilterOption;
        string current = selectedOption == null ? string.Empty : selectedOption.Value;
        filterWeChat.BeginUpdate();
        filterWeChat.Items.Clear();
        filterWeChat.Items.Add(new FilterOption(string.Empty, "全部微信标识"));
        foreach (var item in rules.AccountChoices().OrderBy(item => item.Id))
        {
            string label = string.IsNullOrWhiteSpace(item.Remark) ? item.Id : item.Remark + " · " + item.Id;
            filterWeChat.Items.Add(new FilterOption(item.Id, label));
        }
        int selected = 0;
        for (int i = 0; i < filterWeChat.Items.Count; i++)
            if (((FilterOption)filterWeChat.Items[i]).Value == current) selected = i;
        filterWeChat.SelectedIndex = selected;
        filterWeChat.EndUpdate();
    }

    private void EditWeChatRemark()
    {
        var selectedOption = filterWeChat.SelectedItem as FilterOption;
        string selectedId = selectedOption == null ? null : selectedOption.Value;
        var choices = rules.AccountChoices().ToArray();
        if (choices.Length == 0)
        {
            MessageBox.Show(this, "请先绑定微信窗口。", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using (var dialog = new WeChatRemarkDialog(choices, selectedId))
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            var identity = dialog.Account;
            string previous = identity.Remark;
            bool added = rules.GetWeChat(identity.Id) == null;
            if (added) rules.WeChats.Add(identity);
            identity.Remark = dialog.Remark;
            if (!SaveRules())
            {
                identity.Remark = previous;
                if (added) rules.WeChats.Remove(identity);
            }
            RefreshWeChatFilter();
        }
    }

    private async Task BindCurrentWindow()
    {
        if (enrolling || working) return;
        enrolling = true;
        UpdateRuleButtons();
        Hide();
        try
        {
            Notify("请切回要绑定的微信窗口", "3 秒后读取当前窗口。");
            await Task.Delay(3000);
            if (IsDisposed) return;
            IntPtr window = Native.GetForegroundWindow();
            int process;
            Native.GetWindowThreadProcessId(window, out process);
            bool isWeChat = Native.IsWeChat(process) && ChatView.Read(window) != null;
            ShowSettings();
            if (!isWeChat)
            {
                MessageBox.Show(this, "没有找到微信主窗口，请切回微信后重试。", Text);
                return;
            }
            BindWindow(window, process);
        }
        finally
        {
            enrolling = false;
            if (!IsDisposed) UpdateRuleButtons();
        }
    }

    private bool BindWindow(IntPtr window, int process)
    {
        string previous = BoundAccount(window);
        using (var dialog = new WeChatRemarkDialog(rules.AccountChoices(), previous, true))
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return false;
            var account = dialog.Account ?? new Rules.WeChat("WX-" + Guid.NewGuid().ToString("N").ToUpperInvariant(), dialog.Remark, true);
            int currentProcess;
            Native.GetWindowThreadProcessId(window, out currentProcess);
            if (currentProcess != process || !WindowAccounts.Set(window, account.Id))
            {
                MessageBox.Show(this, "微信窗口已关闭或无法绑定，请切回微信后重试。", Text);
                return false;
            }
            bool added = rules.GetWeChat(account.Id) == null;
            bool oldManual = account.Manual;
            account.Manual = true;
            if (added) rules.WeChats.Add(account);
            if (!SaveRules())
            {
                account.Manual = oldManual;
                if (added) rules.WeChats.Remove(account);
                WindowAccounts.Clear(window);
                if (previous.Length > 0) WindowAccounts.Set(window, previous);
                latest = null;
                inputVersion++;
                return false;
            }
            latest = null;
            inputVersion++;
            status.Text = "已绑定微信账号 " + (string.IsNullOrWhiteSpace(account.Remark) ? account.Id : account.Remark);
            RefreshWeChatFilter();
            return true;
        }
    }

    private void RefreshEntries()
    {
        if (refreshing || entries.Columns.Count != 6) return;
        refreshing = true;
        try
        {
            populating = true;
            strict.Checked = rules.Strict;
            populating = false;
            foreach (var image in titleThumbnails.Values) image.Dispose();
            titleThumbnails.Clear();
            entries.BeginUpdate();
            entries.Items.Clear();
            string nameQuery = filterName.Text.Trim();
            var selectedRule = filterRule.SelectedItem as FilterOption;
            var selectedWeChat = filterWeChat.SelectedItem as FilterOption;
            string ruleQuery = selectedRule == null ? string.Empty : selectedRule.Value;
            string weChatQuery = selectedWeChat == null ? string.Empty : selectedWeChat.Value;
            foreach (var item in rules.Entries.OrderByDescending(item => item.CreatedAt))
            {
                if (nameQuery.Length > 0 && item.Name.IndexOf(nameQuery, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (ruleQuery == "allow" && !item.Allow || ruleQuery == "confirm" && item.Allow) continue;
                if (weChatQuery.Length > 0 && item.WeChatId != weChatQuery) continue;

                var identity = rules.GetWeChat(item.WeChatId);
                string identityLabel = string.IsNullOrWhiteSpace(item.WeChatId) ? "旧版规则"
                    : identity == null || string.IsNullOrWhiteSpace(identity.Remark) ? item.WeChatId
                    : identity.Remark + " · " + item.WeChatId;
                string created = item.CreatedAt == DateTime.MinValue ? "旧版数据"
                    : item.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss");
                string typeLabel = item.Type == ConversationType.Group ? "群聊"
                    : item.Type == ConversationType.Personal ? "个人" : "待确认";
                var thumbnail = ChatTitle.LoadPreview(item.TitleImage);
                var row = new ListViewItem(new[]
                {
                    item.Name, item.Allow ? "白名单" : "灰名单", created, identityLabel, typeLabel,
                    thumbnail == null ? "无标题截图" : "标题截图"
                });
                row.Tag = item;
                entries.Items.Add(row);
                if (thumbnail != null) titleThumbnails[ThumbnailKey(item)] = thumbnail;
            }
            entries.EndUpdate();
            UpdateRuleButtons();
            entries.Invalidate();
            ResizeColumns();
        }
        finally { refreshing = false; }
    }

    private static void StyleButton(Button button, bool primary)
    {
        DisplayLayout.SizeButton(button);
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = primary ? Color.FromArgb(28, 132, 111) : Color.FromArgb(177, 195, 207);
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(28, 137, 112) : Color.FromArgb(239, 246, 250);
        button.BackColor = primary ? Color.FromArgb(23, 154, 119) : Color.White;
        button.ForeColor = primary ? Color.White : Color.FromArgb(48, 66, 78);
        button.Font = new Font(button.Font.FontFamily, 9.5F, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
        button.Margin = new Padding(0, 0, 9, 0);
        button.UseVisualStyleBackColor = false;
    }

    private void ShowSettings()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void SetActive(bool enabled)
    {
        active = enabled;
        searchWindow = IntPtr.Zero;
        inputVersion++;
        status.Text = enabled ? "保护已开启。回车发送和点击发送均可触发检查。" : "保护已暂停。";
        switching.Text = enabled ? "暂停保护" : "恢复保护";
    }

    private void ReadForeground()
    {
        IntPtr window = Native.GetForegroundWindow();
        if (window != inspectedWindow)
        {
            inspectedWindow = window;
            int process;
            Native.GetWindowThreadProcessId(window, out process);
            inspectedIsWeChat = Native.IsWeChat(process);
            Logger.Info("foreground window=" + window + " process=" + process + " wechat=" + inspectedIsWeChat);
        }

        if (!inspectedIsWeChat || !active) return;
        var view = ReadChat(window);
        latest = view;
        if (view == null) Logger.Warn("chat read failed window=" + window);
        else Logger.Info("chat read window=" + window + " account=" + (string.IsNullOrEmpty(view.WeChatId) ? "unbound" : view.WeChatId)
            + " send=" + view.SendEnabled + " bounds=" + view.Bounds.Left + "," + view.Bounds.Top + "," + view.Bounds.Right + "," + view.Bounds.Bottom);
        status.Text = view != null && view.WeChatId.Length == 0
            ? "当前微信窗口未绑定。被拦截的发送操作需要确认。"
            : view == null || !view.SendEnabled
            ? "保护已开启。当前发送按钮未识别或没有可发送的草稿。"
            : "保护已开启。已识别当前微信的发送按钮。";
    }

    private ChatView ReadChat(IntPtr window)
    {
        return ChatView.Read(window, BoundAccount(window));
    }

    private string BoundAccount(IntPtr window)
    {
        return WindowAccounts.Get(window, rules.WeChats.Select(account => account.Id));
    }

    private ChatView ViewFor(IntPtr window)
    {
        ChatView view = latest;
        return view != null && view.Window == window && view.StillInPlace() ? view : null;
    }

    private ChatView ReadTarget(IntPtr window)
    {
        var current = ViewFor(window);
        if (current != null) return current;
        if (window == IntPtr.Zero || window != Native.GetForegroundWindow()) return null;
        if (window == inspectedWindow && !inspectedIsWeChat) return null;
        int process;
        Native.GetWindowThreadProcessId(window, out process);
        return Native.IsWeChat(process) ? ReadChat(window) : null;
    }

    private IntPtr KeyboardEvent(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0)
        {
            var key = (Native.KeyEvent)Marshal.PtrToStructure(data, typeof(Native.KeyEvent));
            int kind = (int)message;
            bool down = kind == Native.KeyDown || kind == Native.SystemKeyDown;
            if (key.Key == Native.Enter && heldReturn)
            {
                if (!down) heldReturn = false;
                return new IntPtr(1);
            }

            var window = Native.GetForegroundWindow();
            if (down && active)
            {
                if (working && latest != null && window == latest.Window) inputVersion++;
                if (key.Key == 0x1B && searchWindow == window) searchWindow = IntPtr.Zero;
                if (key.Key == 0x46 && Native.IsPressed(0x11) && ViewFor(window) != null)
                    searchWindow = window;
                if (key.Key == Native.Enter && kind == Native.KeyDown && searchWindow != window
                    && Native.IsPressed((int)Keys.ControlKey) == rules.SendWithControl
                    && !Native.IsPressed((int)Keys.ShiftKey) && !Native.IsPressed((int)Keys.Menu)
                    && !Native.IsPressed((int)Keys.LWin) && !Native.IsPressed((int)Keys.RWin))
                {
                    var view = ReadTarget(window);
                    if (view != null && view.SendIsEnabledNow()
                        && (rules.SendWithControl || !Native.ImeIsComposing(window)))
                    {
                        heldReturn = true;
                        QueueAttempt(view);
                        return new IntPtr(1);
                    }
                }
            }
        }
        return Native.CallNextHookEx(keyboardHook, code, message, data);
    }

    private IntPtr MouseEvent(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0)
        {
            int kind = (int)message;
            if (kind == Native.LeftDown || kind == Native.LeftUp || kind == Native.RightDown || kind == Native.MouseWheel)
            {
                var mouse = (Native.MouseEvent)Marshal.PtrToStructure(data, typeof(Native.MouseEvent));
                if (kind == Native.LeftUp && heldClick != null)
                {
                    ChatView captured = heldClick;
                    heldClick = null;
                    if (active && captured.Send.Contains(mouse.Position)
                        && Native.GetForegroundWindow() == captured.Window)
                        QueueAttempt(captured);
                    return new IntPtr(1);
                }
                if (active && kind != Native.LeftUp)
                {
                    inputVersion++;
                    IntPtr target = Native.GetForegroundWindow();
                    ChatView view = ReadTarget(target);
                    if (view != null && kind != Native.MouseWheel)
                    {
                        if (kind == Native.LeftDown && view.Send.Contains(mouse.Position))
                        {
                            heldClick = view;
                            return new IntPtr(1);
                        }
                        if (kind == Native.LeftDown)
                            searchWindow = view.Search.Contains(mouse.Position) ? target : IntPtr.Zero;
                    }
                }
            }
        }
        return Native.CallNextHookEx(mouseHook, code, message, data);
    }

    private void QueueAttempt(ChatView original)
    {
        if (working) return;
        working = true;
        int version = inputVersion;
        Logger.Info("send attempt queued window=" + original.Window + " account=" + (string.IsNullOrEmpty(original.WeChatId) ? "unbound" : original.WeChatId)
            + " version=" + version);
        BeginInvoke(new Action(async delegate
        {
            try { await HandleAttempt(original, version); }
            catch (Exception error) { Notify("保护已阻止本次发送。", error.Message); }
            finally { working = false; }
        }));
    }

    private async Task HandleAttempt(ChatView original, int version)
    {
        using (var initial = original.ReadTitle())
        {
            await Task.Delay(58);
            if (!active || version != inputVersion || Native.GetForegroundWindow() != original.Window)
            {
                Logger.Warn("send attempt cancelled before read version=" + version + " current=" + inputVersion);
                return;
            }
            var current = ReadChat(original.Window);
            using (var title = current == null ? null : current.ReadTitle())
            {
                if (initial == null || title == null || initial.Signature != title.Signature
                    || original.WeChatId != current.WeChatId)
                {
                    Logger.Warn("conversation mismatch initial=" + (initial == null ? "null" : Logger.Short(initial.Signature))
                        + " current=" + (title == null ? "null" : Logger.Short(title.Signature))
                        + " accountBefore=" + original.WeChatId + " accountNow=" + (current == null ? "-" : current.WeChatId));
                    Notify("当前会话未能确认", "草稿仍在微信。请看清聊天标题，再重新发送。");
                    return;
                }
                var exactRule = rules.FindRecognized(title.Signature, null, current.WeChatId);
                string recognized = null;
                if (exactRule == null)
                    recognized = await TitleReader.Read(current.Window, title);
                if (!active || version != inputVersion || Native.GetForegroundWindow() != original.Window) return;
                var rule = exactRule ?? rules.FindRecognized(title.Signature, recognized, current.WeChatId);
                Logger.Info("rule match signature=" + Logger.Short(title.Signature) + " recognized=" + Logger.Short(recognized)
                    + " account=" + current.WeChatId + " match=" + (rule == null ? "none" : (rule.Allow ? "allow" : "confirm"))
                    + " fast=" + (exactRule != null && exactRule.Allow));
                if (rules.RequiresConfirmation(title.Signature, recognized, current.WeChatId, rule))
                {
                    using (var dialog = ChatDialog.Confirm(title, rule, current.WeChatId))
                    {
                        if (dialog.ShowDialog() != DialogResult.OK) return;
                        Logger.Info("confirmation accepted account=" + current.WeChatId);
                    }
                    if (!active || !Native.RestoreForConfirmation(original.Window))
                    {
                        Notify("未能恢复原微信窗口", "请切回原聊天查看草稿。");
                        return;
                    }
                    version = inputVersion;
                    await Task.Delay(65);
                }
                if (!active || version != inputVersion || Native.GetForegroundWindow() != original.Window) return;
                var finalView = ReadChat(original.Window);
                using (var finalTitle = finalView == null ? null : finalView.ReadTitle())
                {
                    if (finalTitle == null || finalTitle.Signature != title.Signature
                        || finalView.WeChatId != current.WeChatId)
                    {
                        Logger.Warn("final verification failed finalTitle=" + (finalTitle == null ? "null" : Logger.Short(finalTitle.Signature))
                            + " expectedTitle=" + Logger.Short(title.Signature)
                            + " finalAccount=" + (finalView == null ? "null" : finalView.WeChatId)
                            + " expectedAccount=" + current.WeChatId
                            + " rule=" + (rule == null ? "none" : (rule.Allow ? "allow" : "confirm")));
                        Notify("会话或发送状态已变化", "草稿留在微信。请检查后重新发送。");
                        return;
                    }
                    if (!Native.ClickSendButton(finalView.Window, finalView.SendCenter))
                    {
                        Logger.Error("click send failed");
                        Notify("未能触发微信发送", "请返回原聊天检查草稿。");
                    }
                    else Logger.Info("send click delivered");
                }
            }
        }
    }

    private async Task Enroll(Rules.Entry refresh = null)
    {
        if (enrolling || working) return;
        enrolling = true;
        UpdateRuleButtons();
        Hide();
        try
        {
            Notify(refresh == null ? "请切回要添加的微信聊天" : "请打开该规则对应的微信会话", "3 秒后读取当前聊天标题。");
            await Task.Delay(3000);
            if (IsDisposed) return;
            IntPtr target = Native.GetForegroundWindow();
            int process;
            Native.GetWindowThreadProcessId(target, out process);
            var view = Native.IsWeChat(process) ? ReadChat(target) : null;
            using (var title = view == null ? null : view.ReadTitle())
            {
                if (title == null)
                {
                    ShowSettings();
                    MessageBox.Show(this, "没有读到聊天标题。请打开微信主窗口里的文字聊天，重试时在三秒内切回微信。", Text);
                    return;
                }
                var reading = await TitleReader.ReadWithType(view.Window, title);
                string recognized = reading.Title;
                if (string.IsNullOrWhiteSpace(recognized))
                {
                    ShowSettings();
                    MessageBox.Show(this, "无法核对微信会话标题，这次没有添加规则。", Text);
                    return;
                }
                using (var verified = view.ReadTitle())
                {
                    if (verified == null || verified.Signature != title.Signature)
                    {
                        ShowSettings();
                    MessageBox.Show(this, "会话已切换，请重试。", Text);
                        return;
                    }
                }
                ShowSettings();
                if (view.WeChatId.Length == 0 && !BindWindow(target, process)) return;
                string accountId = BoundAccount(target);
                if (accountId.Length == 0) return;
                if (refresh != null && refresh.WeChatId.Length != 0 && refresh.WeChatId != accountId)
                {
                    MessageBox.Show(this, "当前窗口绑定的微信账号与原规则不同。请切回原账号后重试。", Text);
                    return;
                }
                if (refresh != null && rules.Entries.Any(entry => entry != refresh
                    && entry.WeChatId == accountId && entry.Signature == title.Signature))
                {
                    MessageBox.Show(this, "当前会话已有另一条规则，请核对后重试。", Text);
                    return;
                }
                var old = refresh ?? rules.Find(title.Signature, accountId)
                    ?? rules.FindRecognized(title.Signature, recognized, accountId);
                using (var dialog = ChatDialog.Enroll(title, old, accountId, reading.DetectedType, refresh != null))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    var replacement = new Rules.Entry(dialog.EntryName, title.Signature, dialog.EntryAllow,
                        old == null ? DateTime.Now : old.CreatedAt,
                        accountId, recognized, title.SavePreview(), reading.DetectedType, dialog.TypeOverride);
                    if (old == null)
                    {
                        rules.Entries.Add(replacement);
                        if (!SaveRules()) rules.Entries.Remove(replacement);
                    }
                    else SaveReplacement(old, replacement);
                    RefreshEntries();
                }
            }
        }
        finally { enrolling = false; if (!IsDisposed) UpdateRuleButtons(); }
    }

    private void UpdateRuleButtons()
    {
        refreshRule.Enabled = editRule.Enabled = remove.Enabled = entries.SelectedItems.Count == 1 && !enrolling;
        bindWeChat.Enabled = enroll.Enabled = !enrolling;
    }

    private void EditSelected()
    {
        if (enrolling || working || entries.SelectedItems.Count != 1) return;
        var original = (Rules.Entry)entries.SelectedItems[0].Tag;
        using (var dialog = ChatDialog.EditRule(original))
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            var edited = new Rules.Entry(dialog.EntryName, original.Signature, dialog.EntryAllow,
                original.CreatedAt, original.WeChatId, original.AutoTitle, original.TitleImage,
                original.DetectedType, dialog.TypeOverride);
            var selected = SaveReplacement(original, edited) ? edited : original;
            RefreshEntries();
            foreach (ListViewItem row in entries.Items)
            {
                if (row.Tag != selected) continue;
                row.Selected = true;
                row.EnsureVisible();
                break;
            }
        }
    }

    private bool SaveReplacement(Rules.Entry original, Rules.Entry replacement)
    {
        int index = rules.Entries.IndexOf(original);
        if (index < 0) return false;
        rules.Entries[index] = replacement;
        if (SaveRules()) return true;
        rules.Entries[index] = original;
        return false;
    }

    private void RemoveSelected()
    {
        if (entries.SelectedItems.Count == 0) return;
        var entry = (Rules.Entry)entries.SelectedItems[0].Tag;
        int index = rules.Entries.IndexOf(entry);
        rules.Entries.RemoveAt(index);
        if (!SaveRules()) rules.Entries.Insert(index, entry);
        RefreshEntries();
    }

    private bool SaveRules()
    {
        try { rules.Save(); Logger.Info("rules saved entries=" + rules.Entries.Count + " accounts=" + rules.WeChats.Count); return true; }
        catch (Exception error)
        {
            Logger.Error("rules save failed", error);
            MessageBox.Show(this, "保存配置失败。\n" + error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    private void Notify(string title, string detail)
    {
        tray.ShowBalloonTip(3500, title, detail, ToolTipIcon.Info);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!exitRequested && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        watcher.Stop();
        Native.UnhookWindowsHookEx(keyboardHook);
        Native.UnhookWindowsHookEx(mouseHook);
        tray.Visible = false;
        tray.Dispose();
        watcher.Dispose();
        base.OnFormClosing(e);
    }
}
