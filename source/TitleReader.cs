using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Automation;
using Windows.Graphics.Imaging;
using Windows.Foundation;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

internal static class TitleReader
{
    private static readonly Regex MemberCount = new Regex(@"\s*\(\s*[0-9]+\s*\)\s*$");

    internal sealed class Reading
    {
        internal readonly string Title;
        internal readonly ConversationType DetectedType;

        internal Reading(string title, ConversationType detectedType)
        {
            Title = title;
            DetectedType = detectedType;
        }
    }

    internal static async Task<string> Read(IntPtr window, ChatTitle title)
    {
        // A glyph alone can identify the preview but cannot authorize automatic sending.
        if (title.IsPeriod) return null;
        return (await ReadWithType(window, title)).Title;
    }

    internal static async Task<Reading> ReadWithType(IntPtr window, ChatTitle title)
    {
        if (title.IsPeriod) return new Reading(".", ConversationType.Unknown);
        var header = title.Header;
        using (var copy = new Bitmap(title.Preview))
        using (var selected = title.SelectedName == null ? null : new Bitmap(title.SelectedName))
        {
            var accessible = Task.Run(() => AccessibleTitle(window, header));
            string text = null;
            if (await Task.WhenAny(accessible, Task.Delay(180)) == accessible)
                text = await accessible;
            if (string.IsNullOrWhiteSpace(text))
                text = await Task.Run(() => Recognize(copy));
            string selectedText = string.IsNullOrWhiteSpace(text) || selected == null
                ? null : await Task.Run(() => Recognize(selected));
            return Classify(text, selectedText);
        }
    }

    internal static Reading Classify(string header, string selected)
    {
        if (string.IsNullOrWhiteSpace(header)) return new Reading(header, ConversationType.Unknown);
        string title = Reconcile(header, selected);
        string normalized = header.Normalize(System.Text.NormalizationForm.FormKC);
        Match suffix = MemberCount.Match(normalized);
        bool group = title != null && suffix.Success && suffix.Index > 0;
        return new Reading(title, group ? ConversationType.Group : ConversationType.Unknown);
    }

    internal static string Reconcile(string header, string selected)
    {
        if (string.IsNullOrWhiteSpace(selected) || selected.EndsWith("…", StringComparison.Ordinal)
            || selected.EndsWith("...", StringComparison.Ordinal)) return header;
        if (Key(header) == Key(selected)) return header;
        string withoutCount = MemberCount.Replace(header.Normalize(System.Text.NormalizationForm.FormKC), "");
        return Key(withoutCount) == Key(selected) ? withoutCount : null;
    }

    private static string Key(string text)
    {
        return Regex.Replace(text.Normalize(System.Text.NormalizationForm.FormKC), @"\s+", "");
    }

    private static string AccessibleTitle(IntPtr window, Rectangle header)
    {
        try
        {
            var root = AutomationElement.FromHandle(window);
            var texts = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
            foreach (AutomationElement element in texts)
            {
                var info = element.Current;
                var bounds = info.BoundingRectangle;
                if (!info.IsOffscreen && header.Contains((int)bounds.X, (int)(bounds.Y + bounds.Height / 2))
                    && !string.IsNullOrWhiteSpace(info.Name))
                    return info.Name.Trim();
            }
        }
        catch (Exception) { }
        return null;
    }

    internal static async Task<string> Recognize(Bitmap image)
    {
        string text = await Recognize(image, false);
        return text ?? await Recognize(image, true);
    }

    private static async Task<string> Recognize(Bitmap image, bool enhanceContrast)
    {
        try
        {
            var language = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(item => item.LanguageTag.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
            var engine = language == null ? OcrEngine.TryCreateFromUserProfileLanguages() : OcrEngine.TryCreateFromLanguage(language);
            if (engine == null) return null;
            int scale = enhanceContrast && image.Height < 30 ? 4 : 2;
            int margin = enhanceContrast ? 12 : 0;
            using (var normalized = enhanceContrast ? Normalize(image) : null)
            using (var enlarged = enhanceContrast
                ? new Bitmap(image.Width * scale + margin * 2, image.Height * scale + margin * 2)
                : new Bitmap(image, image.Width * scale, image.Height * scale))
            using (var stream = new MemoryStream())
            {
                if (enhanceContrast)
                using (var graphics = Graphics.FromImage(enlarged))
                {
                    graphics.Clear(Color.White);
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    graphics.DrawImage(normalized ?? image, margin, margin, image.Width * scale, image.Height * scale);
                }
                enlarged.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                using (var random = new InMemoryRandomAccessStream())
                {
                    using (var writer = new DataWriter(random))
                    {
                        writer.WriteBytes(stream.ToArray());
                        await Complete(writer.StoreAsync());
                        writer.DetachStream();
                    }
                    random.Seek(0);
                    var decoder = await Complete(BitmapDecoder.CreateAsync(random));
                    using (var bitmap = await Complete(decoder.GetSoftwareBitmapAsync()))
                    {
                        var result = await Complete(engine.RecognizeAsync(bitmap));
                        string line = result.Lines.Count == 1 ? result.Lines[0].Text.Trim() : null;
                        return string.IsNullOrWhiteSpace(line) || !Regex.IsMatch(line, @"[\p{L}\p{N}]") ? null
                            : Regex.Replace(line, @"(?<=[\u3400-\u9fff])\s+(?=[\u3400-\u9fff])", "");
                    }
                }
            }
        }
        catch (Exception) { return null; }
    }

    private static Bitmap Normalize(Bitmap image)
    {
        var normalized = new Bitmap(image.Width, image.Height);
        Color background = image.GetPixel(0, 0);
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                Color color = image.GetPixel(x, y);
                int contrast = Math.Max(Math.Abs(color.R - background.R), Math.Abs(color.G - background.G));
                int value = 255 - Math.Min(255, contrast * 2);
                normalized.SetPixel(x, y, Color.FromArgb(value, value, value));
            }
        }
        return normalized;
    }

    private static async Task<T> Complete<T>(IAsyncOperation<T> operation)
    {
        try
        {
            for (int attempt = 0; attempt < 200 && operation.Status == AsyncStatus.Started; attempt++)
                await Task.Delay(10);
            if (operation.Status == AsyncStatus.Started)
            {
                operation.Cancel();
                throw new TimeoutException();
            }
            return operation.GetResults();
        }
        finally
        {
            if (operation.Status != AsyncStatus.Started) operation.Close();
        }
    }
}
