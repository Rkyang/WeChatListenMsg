using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed class ChatDialog : Form
{
    private readonly TextBox name = new TextBox();
    private readonly ComboBox mode = new ComboBox();
    private readonly ComboBox conversationType = new ComboBox();
    internal string EntryName { get { return name.Text.Trim(); } }
    internal bool EntryAllow { get { return mode.SelectedIndex == 1; } }
    internal ConversationType? TypeOverride
    {
        get
        {
            if (conversationType.SelectedIndex == 1) return ConversationType.Group;
            if (conversationType.SelectedIndex == 2) return ConversationType.Personal;
            return null;
        }
    }

    private ChatDialog(Bitmap title, Rules.Entry existing, bool edit, string weChatId,
        bool editExisting = false, ConversationType detectedType = ConversationType.Unknown)
    {
        DisplayLayout.Configure(this);
        Font = new Font("Microsoft YaHei UI", 10F);
        Text = editExisting ? "修改规则" : edit ? "添加微信会话" : "发送前请核对收件人";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = !edit;
        TopMost = true;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(520, edit ? 345 : 210);

        var layout = new TableLayoutPanel
        {
            Padding = new Padding(16), ColumnCount = 1
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var heading = new Label
        {
            Text = editExisting ? "修改会话规则" : edit ? "微信当前显示的收件人"
                : existing == null ? "确认发送给微信当前会话？" : "确认发送给「" + existing.Name + "」？",
            Dock = DockStyle.Fill, AutoSize = true,
            TextAlign = ContentAlignment.MiddleLeft
        };
        var titleImage = new PictureBox
        {
            Image = title, SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill,
            AccessibleName = "微信会话标题截图"
        };
        var preview = new Panel { Dock = DockStyle.Fill, Height = 42 };
        preview.Controls.Add(titleImage);
        DisplayLayout.AddRow(layout, heading);
        if (title != null) DisplayLayout.AddRow(layout, preview);

        var note = new Label { AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        if (edit)
        {
            var weChatLabel = new Label
            {
                Text = "微信标识  " + weChatId, AutoSize = true, Dock = DockStyle.Fill,
                ForeColor = Color.FromArgb(74, 102, 119), TextAlign = ContentAlignment.MiddleLeft
            };
            name.Dock = DockStyle.Fill;
            name.AccessibleName = "会话备注";
            name.MaxLength = 90;
            name.Text = existing == null ? "" : existing.Name;
            mode.Dock = DockStyle.Fill;
            mode.DropDownStyle = ComboBoxStyle.DropDownList;
            mode.Items.AddRange(new object[] { "灰名单 · 提醒确认", "白名单 · 直接发送" });
            mode.SelectedIndex = existing != null && existing.Allow ? 1 : 0;
            note.Text = "请输入便于区分的备注。微信里有同名会话时，请使用灰名单。";
            DisplayLayout.AddRow(layout, weChatLabel);
            DisplayLayout.AddRow(layout, name);
            DisplayLayout.AddRow(layout, mode);
            var typeLabel = new Label { Text = "会话类型", AutoSize = true, Dock = DockStyle.Fill };
            conversationType.AccessibleName = typeLabel.Text;
            conversationType.Dock = DockStyle.Fill;
            conversationType.DropDownStyle = ComboBoxStyle.DropDownList;
            conversationType.Items.AddRange(new object[]
            {
                detectedType == ConversationType.Group ? "自动识别 · 群聊" : "自动识别 · 待确认",
                "群聊", "个人"
            });
            var savedType = existing == null ? null : existing.TypeOverride;
            conversationType.SelectedIndex = savedType == ConversationType.Group ? 1
                : savedType == ConversationType.Personal ? 2 : 0;
            DisplayLayout.AddRow(layout, typeLabel);
            DisplayLayout.AddRow(layout, conversationType);
        }
        else
        {
            note.Text = "取消后，草稿会留在微信输入框。";
        }
        DisplayLayout.AddRow(layout, note);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 7, 0, 0)
        };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };
        var accept = new Button { Text = edit ? "保存规则" : "确认发送" };
        Style(cancel, false);
        Style(accept, true);
        if (edit)
        {
            accept.Enabled = EntryName.Length > 0;
            name.TextChanged += delegate { accept.Enabled = EntryName.Length > 0; };
        }
        accept.Click += delegate { DialogResult = DialogResult.OK; };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(accept);
        DisplayLayout.AddRow(layout, buttons);
        DisplayLayout.Attach(this, layout, 280);
        CancelButton = cancel;
        AcceptButton = edit ? accept : cancel;
        Shown += delegate { if (edit) name.Select(); else cancel.Select(); };
    }

    internal static void Style(Button button, bool primary)
    {
        DisplayLayout.SizeButton(button);
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = Color.FromArgb(176, 195, 207);
        button.BackColor = primary ? Color.FromArgb(35, 149, 123) : Color.White;
        button.ForeColor = primary ? Color.White : Color.FromArgb(42, 66, 81);
        button.Font = new Font(button.Font.FontFamily, 9.5F, FontStyle.Bold);
        button.UseVisualStyleBackColor = false;
    }

    internal static ChatDialog Confirm(ChatTitle title, Rules.Entry existing, string weChatId)
    {
        return new ChatDialog(title.Preview, existing, false, weChatId);
    }

    internal static ChatDialog Enroll(ChatTitle title, Rules.Entry existing, string weChatId,
        ConversationType detectedType = ConversationType.Unknown, bool refresh = false)
    {
        var dialog = new ChatDialog(title.Preview, existing, true, weChatId, false, detectedType);
        if (refresh) dialog.Text = "重新识别会话";
        return dialog;
    }

    internal static ChatDialog EditRule(Rules.Entry existing)
    {
        return new ChatDialog(null, existing, true, existing.WeChatId, true, existing.DetectedType);
    }
}
