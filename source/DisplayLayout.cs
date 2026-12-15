using System;
using System.Drawing;
using System.Windows.Forms;

internal static class DisplayLayout
{
    internal static void Configure(Form form)
    {
        form.SuspendLayout();
        form.AutoScaleDimensions = new SizeF(96, 96);
        form.AutoScaleMode = AutoScaleMode.Dpi;
    }

    internal static void Attach(Form form, TableLayoutPanel content, int minimumWidth, Control body = null)
    {
        var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        viewport.Controls.Add(content);
        form.Controls.Add(viewport);

        bool arranging = false;
        Action arrange = delegate
        {
            if (arranging || !viewport.IsHandleCreated) return;
            arranging = true;
            try
            {
                int width = Math.Max(viewport.ClientSize.Width, Scale(form, minimumWidth));
                if (content.Width != width) content.Width = width;
                foreach (Control control in content.Controls)
                {
                    var label = control as Label;
                    if (label != null && label.AutoSize)
                        label.MaximumSize = new Size(Math.Max(1, width - content.Padding.Horizontal - label.Margin.Horizontal), 0);
                }
                int minimumHeight = content.GetPreferredSize(new Size(width, 0)).Height;
                if (body != null)
                    minimumHeight += Scale(form, 120)
                        - body.GetPreferredSize(new Size(width, 0)).Height;
                var size = new Size(width, Math.Max(viewport.ClientSize.Height, minimumHeight));
                if (viewport.AutoScrollMinSize != new Size(Scale(form, minimumWidth), minimumHeight))
                    viewport.AutoScrollMinSize = new Size(Scale(form, minimumWidth), minimumHeight);
                if (content.Size != size) content.Size = size;
            }
            finally { arranging = false; }
        };
        viewport.SizeChanged += delegate { arrange(); };
        viewport.Layout += delegate { arrange(); };
        form.Load += delegate
        {
            Fit(form);
            arrange();
        };
        form.DpiChanged += delegate
        {
            form.BeginInvoke(new Action(delegate
            {
                if (form.IsDisposed) return;
                Fit(form);
                arrange();
            }));
        };
        form.ResumeLayout(true);
    }

    internal static int Scale(Control control, int logicalPixels)
    {
        return (int)Math.Round(logicalPixels * control.DeviceDpi / 96.0);
    }

    private static void Fit(Form form)
    {
        if (form.WindowState != FormWindowState.Normal) return;
        var area = Screen.FromControl(form).WorkingArea;
        var size = new Size(Math.Min(form.Width, area.Width), Math.Min(form.Height, area.Height));
        var position = new Point(Math.Max(area.Left, Math.Min(form.Left, area.Right - size.Width)),
            Math.Max(area.Top, Math.Min(form.Top, area.Bottom - size.Height)));
        form.Bounds = new Rectangle(position, size);
    }

    internal static void SizeButton(Button button, int horizontalPadding = 18)
    {
        button.AutoSize = true;
        button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        button.Padding = new Padding(horizontalPadding, 6, horizontalPadding, 6);
    }

    internal static void AddRow(TableLayoutPanel layout, Control control)
    {
        int row = layout.RowCount;
        layout.RowCount = row + 1;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var combo = control as ComboBox;
        if (combo == null)
        {
            layout.Controls.Add(control, 0, row);
            return;
        }
        var field = new Panel { Dock = DockStyle.Fill, Height = combo.PreferredHeight, Margin = combo.Margin };
        combo.Dock = DockStyle.Top;
        combo.SizeChanged += delegate { field.Height = combo.Height; };
        field.Controls.Add(combo);
        layout.Controls.Add(field, 0, row);
    }
}
