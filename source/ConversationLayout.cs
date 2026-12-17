using System;
using System.Drawing;

internal static class ConversationLayout
{
    internal static int Divider(Bitmap image, double scale)
    {
        int gap = Math.Max(3, (int)(5 * scale));
        int left = (int)(140 * scale);
        int right = Math.Min(image.Width * 2 / 3, image.Width - (int)(175 * scale));
        int[] rows = { image.Height / 5, image.Height / 3, image.Height * 5 / 12,
            image.Height / 2, image.Height * 7 / 12 };
        int best = -1, bestScore = 0;
        for (int x = left; x < right; x++)
        {
            int hits = 0, score = 0;
            foreach (int y in rows)
            {
                int a = image.GetPixel(x - gap, y).R;
                int b = image.GetPixel(x + gap, y).R;
                int edge = Math.Abs(image.GetPixel(x, y).R - image.GetPixel(x - 1, y).R);
                int center = image.GetPixel(x, y).R;
                bool boundary = Math.Abs(a - b) >= 7 && edge >= 5;
                bool separator = center <= Math.Min(a, b) - 8
                    && Math.Abs(a - image.GetPixel(x - 2, y).R) <= 5;
                if ((!boundary && !separator)
                    || Math.Abs(a - image.GetPixel(x - gap * 2, y).R) > 5
                    || Math.Abs(b - image.GetPixel(x + gap * 2, y).R) > 5) continue;
                hits++;
                score += Math.Min(edge, 30);
            }
            if (hits >= 3 && score > bestScore)
            {
                best = x;
                bestScore = score;
            }
        }
        return best;
    }

    internal static Rectangle Title(Bitmap header, double scale)
    {
        bool punctuation;
        return Title(header, scale, out punctuation);
    }

    internal static Rectangle Title(Bitmap header, double scale, out bool punctuation)
    {
        punctuation = false;
        int bottom = TitleBottom(header, scale);
        int lead = (int)(8 * scale);
        int probe = Math.Min(header.Width, (int)(115 * scale));
        int first = -1, last = -1;
        for (int y = (int)(10 * scale); y < bottom; y++)
        {
            int ink = 0;
            for (int x = lead; x < probe; x++)
                if (IsInk(header, x, y)) ink++;
            if (ink >= Math.Max(2, (int)(2 * scale)))
            {
                if (first < 0) first = y;
                last = y;
            }
            if (last < 0 || y - last < Math.Max(2, (int)(3 * scale))) continue;
            if (last - first >= 6 * scale) break;
            first = last = -1;
        }
        if (first < 0 || last - first < 6 * scale || last - first > 23 * scale)
            return PeriodTitle(header, scale, bottom, out punctuation);
        int start = -1, end = -1;
        for (int x = lead; x < header.Width; x++)
        {
            if (end >= 0 && x - end > 19 * scale) break;
            for (int y = first; y <= last; y++)
            {
                if (!IsInk(header, x, y)) continue;
                if (start < 0) start = x;
                end = x;
                break;
            }
        }
        if (start < 0 || start > 34 * scale || end >= header.Width - 3 || end - start < 4 * scale)
            return PeriodTitle(header, scale, bottom, out punctuation);
        return Rectangle.FromLTRB(start - 3, Math.Max(0, first - (int)(4 * scale)),
            Math.Min(header.Width, end + 6), Math.Min(bottom, last + (int)(5 * scale)));
    }

    private static int TitleBottom(Bitmap header, double scale)
    {
        int offset = Math.Max(1, (int)Math.Round(scale * 2));
        int right = Math.Min(header.Width - 1, (int)(110 * scale));
        int left = (int)(36 * scale);
        if (right <= left) return header.Height;
        // The reminder card starts with a broad background change under the title.
        for (int y = (int)(55 * scale); y + offset < header.Height; y++)
        {
            int across = 0;
            for (int x = left; x < right; x += offset)
                if (Math.Abs(header.GetPixel(x, y).R - header.GetPixel(1, y).R) >= 12
                    && Math.Abs(header.GetPixel(x, y + offset).R - header.GetPixel(1, y + offset).R) >= 12)
                    across += offset;
            if (across >= (right - left) * 0.85) return y;
        }
        return header.Height;
    }

    private static Rectangle PeriodTitle(Bitmap header, double scale, int bottom, out bool punctuation)
    {
        punctuation = false;
        int firstX = header.Width, firstY = header.Height, lastX = -1, lastY = -1, pixels = 0;
        int limit = Math.Min(header.Width, (int)(110 * scale));
        // Look for a single compact mark at the normal text baseline, above any reminder card.
        for (int y = (int)(12 * scale); y < bottom; y++)
        for (int x = (int)(6 * scale); x < limit; x++)
        {
            if (!IsInk(header, x, y)) continue;
            pixels++;
            firstX = Math.Min(firstX, x);
            firstY = Math.Min(firstY, y);
            lastX = Math.Max(lastX, x);
            lastY = Math.Max(lastY, y);
        }
        int width = lastX - firstX + 1, height = lastY - firstY + 1;
        if (pixels < 2 || firstX > 34 * scale || firstY < 24 * scale
            || width > 4 * scale || height > 4 * scale
            || pixels * 2 < width * height || lastY >= bottom - 1)
            return Rectangle.Empty;
        punctuation = true;
        return Rectangle.FromLTRB(Math.Max(0, firstX - (int)(5 * scale)),
            Math.Max(0, firstY - (int)(5 * scale)),
            Math.Min(header.Width, lastX + (int)(6 * scale)),
            Math.Min(bottom, lastY + (int)(6 * scale)));
    }

    internal static Rectangle SelectedName(Bitmap image, int divider, double scale)
    {
        // The green selection spans the row. Test the blank strip next to the divider.
        int x = divider - (int)(6 * scale);
        int start = -1;
        int end = -1;
        for (int y = (int)(80 * scale); y < image.Height - (int)(26 * scale); y++)
        {
            Color pixel = image.GetPixel(x, y);
            bool green = pixel.G - pixel.R >= 55 && pixel.G - pixel.B >= 26;
            if (green && start < 0) start = y;
            if (!green && start >= 0)
            {
                int height = y - start;
                if (height >= 45 * scale && height <= 85 * scale)
                {
                    end = y;
                    break;
                }
                start = -1;
            }
        }
        if (end < 0) return Rectangle.Empty;
        int left = (int)(116 * scale);
        int right = divider - (int)(40 * scale);
        if (right <= left) return Rectangle.Empty;
        int top = start + (int)(12 * scale);
        int bottom = Math.Min(end, start + (int)(33 * scale));
        int last = -1;
        for (int column = left; column < right; column++)
        {
            if (last >= left && column - last > 15 * scale) break;
            for (int y = top; y < bottom; y++)
            {
                var pixel = image.GetPixel(column, y);
                if (pixel.R < 150 || pixel.B < 150) continue;
                last = column;
                break;
            }
        }
        if (last < left) return Rectangle.Empty;
        return Rectangle.FromLTRB(left, top, Math.Min(right, last + (int)(5 * scale)), bottom);
    }

    private static bool IsInk(Bitmap image, int x, int y)
    {
        Color background = image.GetPixel(1, y);
        Color ink = image.GetPixel(x, y);
        // Ignore colorful badges and unread indicators.
        return Math.Abs(ink.R - ink.G) < 34 && Math.Abs(ink.R - ink.B) < 34
            && Math.Abs(background.R - ink.R) > 67;
    }
}
