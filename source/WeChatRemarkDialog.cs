using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed class WeChatRemarkDialog : Form
{
    private sealed class Choice
    {
        internal readonly Rules.WeChat WeChat;
        internal Choice(Rules.WeChat weChat) { WeChat = weChat; }
        public override string ToString()
        {
            return string.IsNullOrWhiteSpace(WeChat.Remark)
                ? WeChat.Id : WeChat.Remark + " · " + WeChat.Id;
        }
    }

    private readonly ComboBox identities = new ComboBox();
    private readonly TextBox remark = new TextBox();
    internal string Remark { get { return remark.Text.Trim(); } }
    internal Rules.WeChat Account
    {
        get
        {
            var choice = identities.SelectedItem as Choice;
            return choice == null ? null : choice.WeChat;
        }
    }

    internal WeChatRemarkDialog(IEnumerable<Rules.WeChat> items, string selectedId, bool bind = false)
    {
        DisplayLayout.Configure(this);
        Text = bind ? "绑定微信窗口" : "备注微信";
        Font = new Font("Microsoft YaHei UI", 10F);
        BackColor = Color.FromArgb(247, 250, 252);
        ForeColor = Color.FromArgb(38, 54, 69);
        ClientSize = new Size(510, 218);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;

        var layout = new TableLayoutPanel
        {
            Padding = new Padding(18), ColumnCount = 1,
            BackColor = Color.White
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var description = new Label
        {
            Text = bind ? "选择这个窗口登录的微信账号。" : "选择要修改备注的微信账号。",
            Dock = DockStyle.Fill, AutoSize = true, ForeColor = Color.FromArgb(83, 111, 128),
            TextAlign = ContentAlignment.MiddleLeft
        };
        identities.Dock = DockStyle.Fill;
        identities.DropDownStyle = ComboBoxStyle.DropDownList;
        identities.FlatStyle = FlatStyle.Flat;
        identities.BackColor = Color.White;
        identities.Items.AddRange(items.OrderBy(item => item.Id).Select(item => (object)new Choice(item)).ToArray());
        if (bind) identities.Items.Add("新建账号标识");
        for (int i = 0; i < identities.Items.Count; i++)
        {
            var choice = identities.Items[i] as Choice;
            if (choice != null && choice.WeChat.Id == selectedId) identities.SelectedIndex = i;
        }
        if (identities.SelectedIndex < 0 && (!bind || identities.Items.Count == 1)) identities.SelectedIndex = 0;
        var remarkLabel = new Label
        {
            Text = "微信备注", Dock = DockStyle.Fill, AutoSize = true, TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font(Font, FontStyle.Bold), ForeColor = Color.FromArgb(49, 73, 91)
        };
        remark.Dock = DockStyle.Fill;
        remark.MaxLength = 80;
        remark.BorderStyle = BorderStyle.FixedSingle;
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, 7, 0, 0)
        };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };
        var save = new Button { Text = bind ? "绑定" : "保存备注" };
        ChatDialog.Style(save, true);
        ChatDialog.Style(cancel, false);
        save.Click += delegate { DialogResult = DialogResult.OK; };
        Action update = delegate
        {
            save.Enabled = identities.SelectedIndex >= 0 && (!bind || Account != null || Remark.Length > 0);
        };
        Action refresh = delegate
        {
            remark.Text = Account == null ? string.Empty : Account.Remark;
            remark.ReadOnly = bind && Account != null;
            update();
        };
        identities.SelectedIndexChanged += delegate { refresh(); };
        remark.TextChanged += delegate { update(); };
        refresh();
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(save);
        DisplayLayout.AddRow(layout, description);
        DisplayLayout.AddRow(layout, identities);
        DisplayLayout.AddRow(layout, remarkLabel);
        DisplayLayout.AddRow(layout, remark);
        DisplayLayout.AddRow(layout, buttons);
        DisplayLayout.Attach(this, layout, 280);
        CancelButton = cancel;
        AcceptButton = save;
    }

}
