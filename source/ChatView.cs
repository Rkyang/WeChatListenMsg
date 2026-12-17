using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.IO;

internal sealed class ChatView
{
    internal readonly IntPtr Window;
    internal readonly Native.Rectangle Bounds;
    internal readonly Native.Rectangle Search;
    internal readonly Native.Rectangle Send;
    internal readonly bool SendEnabled;
    internal readonly string WeChatId;
    private readonly double scale;

    private ChatView(IntPtr window, Native.Rectangle bounds, Native.Rectangle search,
        Native.Rectangle send, bool enabled, string weChatId, double scale)
    {
        Window = window;
        Bounds = bounds;
        Search = search;
        Send = send;
        SendEnabled = enabled;
        WeChatId = weChatId;
        this.scale = scale;
    }

    internal Native.Point SendCenter
    {
        get { return new Native.Point { X = (Send.Left + Send.Right) / 2, Y = (Send.Top + Send.Bottom) / 2 }; }
    }

    internal bool StillInPlace()
    {
        Native.Rectangle current;
        return Native.GetClientBounds(Window, out current) && Bounds.Equals(current);
    }

    private static int Scale(double scale, int value) { return (int)Math.Round(scale * value); }

    internal static ChatView Read(IntPtr window, string weChatId = "")
    {
        Native.Rectangle bounds;
        if (window == IntPtr.Zero || Native.GetForegroundWindow() != window
            || !Native.GetClientBounds(window, out bounds)) return null;
        uint dpi = Native.GetDpiForWindow(window);
        double scale = dpi == 0 ? 1.0 : dpi / 96.0;
        int width = bounds.Right - bounds.Left;
        int height = bounds.Bottom - bounds.Top;
        if (width < Scale(scale, 600) || height < Scale(scale, 420)) return null;
        Native.Rectangle button;
        bool enabled = FindSendButton(window, bounds, scale, out button);
        var search = new Native.Rectangle
        {
            Left = bounds.Left + Scale(scale, 58), Right = bounds.Left + Scale(scale, 140),
            Top = bounds.Top + Scale(scale, 19), Bottom = bounds.Top + Scale(scale, 76)
        };
        return new ChatView(window, bounds, search, button, enabled, weChatId, scale);
    }

    internal static string CandidateAccountId(IntPtr window)
    {
        Native.Rectangle bounds;
        if (window == IntPtr.Zero || !Native.GetClientBounds(window, out bounds)) return string.Empty;
        uint dpi = Native.GetDpiForWindow(window);
        double scale = dpi == 0 ? 1.0 : dpi / 96.0;
        int size = Scale(scale, 40);
        using (var avatar = Capture(new Rectangle(bounds.Left + Scale(scale, 10), bounds.Top, size, size)))
        using (var normalized = new Bitmap(18, 18, PixelFormat.Format24bppRgb))
        {
            if (avatar == null) return string.Empty;
            using (var graphics = Graphics.FromImage(normalized))
            {
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                graphics.DrawImage(avatar, new Rectangle(0, 0, 18, 18));
            }
            var area = new Rectangle(0, 0, 18, 18);
            var data = normalized.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            byte[] pixels = new byte[Math.Abs(data.Stride) * normalized.Height];
            try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
            finally { normalized.UnlockBits(data); }
            string executable = Native.GetProcessPath(window).ToLowerInvariant();
            byte[] pathBytes = System.Text.Encoding.UTF8.GetBytes(executable);
            byte[] identity = new byte[pathBytes.Length + pixels.Length];
            Buffer.BlockCopy(pathBytes, 0, identity, 0, pathBytes.Length);
            Buffer.BlockCopy(pixels, 0, identity, pathBytes.Length, pixels.Length);
            using (var hash = SHA256.Create())
                return "WX-" + BitConverter.ToString(hash.ComputeHash(identity), 0, 6).Replace("-", "");
        }
    }

    private static bool OwnsButton(IntPtr window, Native.Rectangle button, double scale)
    {
        var anchor = new Native.Point { X = button.Left + Scale(scale, 12), Y = button.Top + Scale(scale, 9) };
        return Native.RootAt(anchor) == window;
    }

    private static bool FindSendButton(IntPtr window, Native.Rectangle bounds, double scale, out Native.Rectangle button)
    {
        int left = Math.Max(bounds.Left + Scale(scale, 200), bounds.Right - Scale(scale, 360));
        int right = bounds.Right - Scale(scale, 5);
        int top = Math.Max(bounds.Top + Scale(scale, 300), bounds.Bottom - Scale(scale, 240));
        int bottom = bounds.Bottom - Scale(scale, 5);
        using (var image = Capture(new Rectangle(left, top, right - left, bottom - top)))
        {
            if (image != null)
            {
                var area = new Rectangle(0, 0, image.Width, image.Height);
                var data = image.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                var pixels = new byte[Math.Abs(data.Stride) * image.Height];
                try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
                finally { image.UnlockBits(data); }
                int minWidth = Scale(scale, 34);
                int maxWidth = Scale(scale, 165);
                int minHeight = Scale(scale, 18);
                int maxHeight = Scale(scale, 55);
                for (int y = image.Height - 1; y >= Math.Max(0, image.Height - Scale(scale, 64)); y--)
                {
                    for (int x = image.Width - 1; x >= 0;)
                    {
                        if (!IsSendGreen(pixels, data.Stride, x, y)) { x--; continue; }
                        int x1 = x;
                        while (x >= 0 && IsSendGreen(pixels, data.Stride, x, y)) x--;
                        int x0 = x + 1, y0 = y, y1 = y;
                        int candidateWidth = x1 - x0 + 1;
                        if (candidateWidth < minWidth || candidateWidth > maxWidth
                            || image.Width - x1 > Scale(scale, 70)) continue;
                        int sampleX = x0 + Scale(scale, 7);
                        while (y0 > 0 && IsSendGreen(pixels, data.Stride, sampleX, y0 - 1)) y0--;
                        while (y1 + 1 < image.Height && IsSendGreen(pixels, data.Stride, sampleX, y1 + 1)) y1++;
                        int candidateHeight = y1 - y0 + 1;
                        if (candidateHeight < minHeight || candidateHeight > maxHeight
                            || image.Height - y1 > Scale(scale, 47)) continue;
                        button = new Native.Rectangle
                        {
                            Left = left + x0, Right = left + x1 + 1,
                            Top = top + y0, Bottom = top + y1 + 1
                        };
                        if (OwnsButton(window, button, scale)) return true;
                    }
                }
            }
        }

        button = new Native.Rectangle
        {
            Left = bounds.Right - Scale(scale, 114),
            Right = bounds.Right - Scale(scale, 18),
            Top = bounds.Bottom - Scale(scale, 48),
            Bottom = bounds.Bottom - Scale(scale, 16)
        };
        return false;
    }

    private static bool IsSendGreen(Color color)
    {
        return color.G >= 125 && color.G >= color.R + 45 && color.G >= color.B + 26;
    }

    private static bool IsSendGreen(byte[] pixels, int stride, int x, int y)
    {
        int pixel = y * stride + x * 3;
        int blue = pixels[pixel], green = pixels[pixel + 1], red = pixels[pixel + 2];
        return green >= 125 && green >= red + 45 && green >= blue + 26;
    }

    internal bool SendIsEnabledNow()
    {
        return OwnsButton(Window, Send, scale) && ReadButton(Send, scale);
    }

    private static bool ReadButton(Native.Rectangle button, double scale)
    {
        var patch = new Rectangle(button.Left + Scale(scale, 12), button.Top + Scale(scale, 9),
            Scale(scale, 7), Scale(scale, 12));
        using (var sample = Capture(patch))
        {
            if (sample == null) return false;
            var tone = sample.GetPixel(sample.Width / 2, sample.Height / 2);
            return IsSendGreen(tone);
        }
    }

    internal ChatTitle ReadTitle()
    {
        Native.Rectangle content;
        if (Native.GetForegroundWindow() != Window || !Native.GetClientBounds(Window, out content)
            || !Bounds.Equals(content)) return null;
        using (var layout = Capture(Rectangle.FromLTRB(Bounds.Left, Bounds.Top, Bounds.Right, Bounds.Bottom)))
        {
            if (layout == null) return null;
            int split = ConversationLayout.Divider(layout, scale);
            if (split < 0) return null;
            int left = split + Scale(scale, 3);
            int right = Math.Min(layout.Width - Scale(scale, 120), left + Scale(scale, 490));
            if (right - left < Scale(scale, 46)) return null;
            Rectangle rect;
            bool punctuation;
            using (var header = layout.Clone(new Rectangle(left, 0, right - left, Scale(scale, 78)), PixelFormat.Format24bppRgb))
                rect = ConversationLayout.Title(header, scale, out punctuation);
            if (rect.IsEmpty) return null;
            rect.Offset(left, 0);
            var start = new Native.Point { X = Bounds.Left + rect.Left, Y = Bounds.Top + rect.Top + rect.Height / 2 };
            var end = new Native.Point { X = Bounds.Left + rect.Right - 1, Y = start.Y };
            if (Native.RootAt(start) != Window || Native.RootAt(end) != Window) return null;
            using (var crop = layout.Clone(rect, PixelFormat.Format24bppRgb))
            {
                var title = ChatTitle.FromCrop(crop, punctuation);
                if (title != null)
                {
                    title.Header = new Rectangle(start.X - Scale(scale, 4), Bounds.Top + rect.Top,
                        rect.Width + Scale(scale, 8), rect.Height);
                    var selected = ConversationLayout.SelectedName(layout, split, scale);
                    if (!selected.IsEmpty) title.SelectedName = layout.Clone(selected, PixelFormat.Format24bppRgb);
                }
                return title;
            }
        }
    }

    private static Bitmap Capture(Rectangle area)
    {
        if (area.Width <= 0 || area.Height <= 0) return null;
        var image = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb);
        try
        {
            using (var graphics = Graphics.FromImage(image))
                graphics.CopyFromScreen(area.Location, System.Drawing.Point.Empty, area.Size);
            return image;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            image.Dispose();
            return null;
        }
    }
}

internal sealed class ChatTitle : IDisposable
{
    internal readonly string Signature;
    internal readonly Bitmap Preview;
    internal readonly bool IsPeriod;
    internal Rectangle Header;
    internal Bitmap SelectedName;

    private ChatTitle(string signature, Bitmap image, bool punctuation)
    {
        Signature = signature;
        Preview = image;
        IsPeriod = punctuation;
    }

    internal static ChatTitle FromCrop(Bitmap crop, bool punctuation = false)
    {
        var area = new Rectangle(0, 0, crop.Width, crop.Height);
        var data = crop.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        byte[] raw = new byte[Math.Abs(data.Stride) * crop.Height];
        try { Marshal.Copy(data.Scan0, raw, 0, raw.Length); }
        finally { crop.UnlockBits(data); }

        int bg = (raw[0] + raw[1] + raw[2]) / 3;
        int first = crop.Width, last = -1, top = crop.Height, bottom = -1;
        int count = 0;
        var ink = new byte[crop.Width, crop.Height];
        for (int y = 0; y < crop.Height; y++)
        {
            for (int x = 0; x < crop.Width; x++)
            {
                int i = y * data.Stride + x * 3;
                int level = (raw[i] + raw[i + 1] + raw[i + 2]) / 3;
                if (Math.Abs(bg - level) < 67) continue;
                ink[x, y] = 1;
                first = Math.Min(first, x);
                last = Math.Max(last, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
                count++;
            }
        }

        if (first > 17 || last >= crop.Width - 3 || top == 0 || bottom == crop.Height - 1
            || (punctuation ? count < 2 : count < 12 || bottom - top < 5)) return null;
        int width = last - first + 1;
        int height = bottom - top + 1;
        var pixels = new byte[width * height + 4];
        pixels[0] = (byte)width;
        pixels[1] = (byte)(width >> 8);
        pixels[2] = (byte)height;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[4 + y * width + x] = ink[first + x, top + y];
        string signature;
        using (var hash = SHA256.Create()) signature = Convert.ToBase64String(hash.ComputeHash(pixels));
        int previewWidth = Math.Min(crop.Width - first, width + 12);
        return new ChatTitle(signature, crop.Clone(new Rectangle(Math.Max(0, first - 3), 0, previewWidth, crop.Height), crop.PixelFormat), punctuation);
    }

    internal string SavePreview()
    {
        using (var stream = new MemoryStream())
        {
            Preview.Save(stream, ImageFormat.Png);
            return Convert.ToBase64String(stream.ToArray());
        }
    }

    internal static Bitmap LoadPreview(string encoded)
    {
        if (string.IsNullOrEmpty(encoded)) return null;
        try
        {
            byte[] bytes = Convert.FromBase64String(encoded);
            using (var stream = new MemoryStream(bytes))
            using (var image = Image.FromStream(stream))
                return new Bitmap(image);
        }
        catch (FormatException) { return null; }
        catch (ArgumentException) { return null; }
    }

    public void Dispose()
    {
        Preview.Dispose();
        if (SelectedName != null) SelectedName.Dispose();
    }
}
