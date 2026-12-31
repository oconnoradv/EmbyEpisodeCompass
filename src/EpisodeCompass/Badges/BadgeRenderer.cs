using System;
using System.Collections.Generic;
using System.IO;
using SkiaSharp;

namespace EpisodeCompass.Badges
{
    /// <summary>Draws badges with a built-in bitmap font so rendering does not depend on server fonts.</summary>
    internal static class BadgeRenderer
    {
        private const int GlyphWidth = 5;
        private const int GlyphHeight = 7;

        private static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
        {
            ['0'] = "01110 10001 10011 10101 11001 10001 01110",
            ['1'] = "00100 01100 00100 00100 00100 00100 01110",
            ['2'] = "01110 10001 00001 00010 00100 01000 11111",
            ['3'] = "11111 00010 00100 00010 00001 10001 01110",
            ['4'] = "00010 00110 01010 10010 11111 00010 00010",
            ['5'] = "11111 10000 11110 00001 00001 10001 01110",
            ['6'] = "00110 01000 10000 11110 10001 10001 01110",
            ['7'] = "11111 00001 00010 00100 01000 01000 01000",
            ['8'] = "01110 10001 10001 01110 10001 10001 01110",
            ['9'] = "01110 10001 10001 01111 00001 00010 01100",
            ['C'] = "01110 10001 10000 10000 10000 10001 01110",
            ['G'] = "01110 10001 10000 10111 10001 10001 01111",
            ['I'] = "01110 00100 00100 00100 00100 00100 01110",
            ['M'] = "10001 11011 10101 10101 10001 10001 10001",
            ['N'] = "10001 10001 11001 10101 10011 10001 10001",
            ['O'] = "01110 10001 10001 10001 10001 10001 01110",
            ['P'] = "11110 10001 10001 11110 10000 10000 10000",
            ['S'] = "01111 10000 10000 01110 00001 00001 11110",
            ['U'] = "10001 10001 10001 10001 10001 10001 01110",
            ['?'] = "01110 10001 00001 00010 00100 00000 00100",
            ['!'] = "00100 00100 00100 00100 00100 00000 00100",
            [' '] = "00000 00000 00000 00000 00000 00000 00000"
        };

        private static readonly SKColor MissingColor = new SKColor(0xC6, 0x28, 0x28);
        private static readonly SKColor UpcomingColor = new SKColor(0x15, 0x65, 0xC0);

        public static void Render(string inputFile, string outputFile, BadgeSpec spec)
        {
            using (var source = SKBitmap.Decode(inputFile))
            {
                if (source == null) throw new InvalidDataException("The poster could not be decoded.");
                using (var surface = SKSurface.Create(new SKImageInfo(source.Width, source.Height)))
                {
                    var canvas = surface.Canvas;
                    canvas.DrawBitmap(source, 0, 0);
                    Draw(canvas, source.Width, source.Height, spec);
                    canvas.Flush();
                    using (var image = surface.Snapshot())
                    using (var data = image.Encode(Format(outputFile), 92))
                    using (var output = File.Create(outputFile))
                        data.SaveTo(output);
                }
            }
        }

        private static void Draw(SKCanvas canvas, int width, int height, BadgeSpec spec)
        {
            var lines = new List<Tuple<string, SKColor, bool>>();
            var suffix = spec.Stale ? " ?" : "";
            if (spec.Missing > 0) lines.Add(Tuple.Create(Count(spec.Missing) + " MISSING" + suffix, MissingColor, true));
            if (spec.Upcoming > 0) lines.Add(Tuple.Create(Count(spec.Upcoming) + " UPCOMING" + suffix, UpcomingColor, false));

            var longest = 0;
            foreach (var line in lines) longest = Math.Max(longest, TextUnits(line.Item1) + (line.Item3 ? 9 : 0));
            // Stay in the left 70% of the poster, clear of Emby's unplayed-count indicator at the top right.
            var unit = Math.Max(1f, Math.Min(width * 0.7f / (longest + 9), height / 40f));
            var top = unit * 3;
            foreach (var line in lines)
            {
                var icon = line.Item3 ? 9 : 0;
                var box = new SKRect(unit * 3, top, unit * (3 + TextUnits(line.Item1) + icon + 6), top + unit * (GlyphHeight + 4));
                using (var paint = new SKPaint { Color = line.Item2, IsAntialias = true })
                    canvas.DrawRoundRect(box, unit * 2, unit * 2, paint);
                using (var paint = new SKPaint { Color = SKColors.White, IsAntialias = false })
                {
                    var x = box.Left + unit * 3;
                    var y = box.Top + unit * 2;
                    if (line.Item3)
                    {
                        DrawWarning(canvas, x, y, unit);
                        x += unit * icon;
                    }
                    DrawText(canvas, line.Item1, x, y, unit, paint);
                }
                top = box.Bottom + unit * 2;
            }
        }

        private static string Count(int value) => value > 999 ? "999" : value.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static int TextUnits(string text) => text.Length * (GlyphWidth + 1) - 1;

        private static void DrawWarning(SKCanvas canvas, float x, float y, float unit)
        {
            using (var path = new SKPath())
            using (var fill = new SKPaint { Color = new SKColor(0xFF, 0xD5, 0x4F), IsAntialias = true })
            using (var mark = new SKPaint { Color = SKColors.Black })
            {
                path.MoveTo(x + unit * 3.5f, y);
                path.LineTo(x + unit * 7, y + unit * GlyphHeight);
                path.LineTo(x, y + unit * GlyphHeight);
                path.Close();
                canvas.DrawPath(path, fill);
                canvas.DrawRect(SKRect.Create(x + unit * 3, y + unit * 2.5f, unit, unit * 2.2f), mark);
                canvas.DrawRect(SKRect.Create(x + unit * 3, y + unit * 5.4f, unit, unit), mark);
            }
        }

        private static void DrawText(SKCanvas canvas, string text, float x, float y, float unit, SKPaint paint)
        {
            foreach (var character in text)
            {
                var rows = Glyphs.TryGetValue(character, out var glyph) ? glyph.Split(' ') : null;
                if (rows != null)
                    for (var row = 0; row < GlyphHeight; row++)
                        for (var column = 0; column < GlyphWidth; column++)
                            if (rows[row][column] == '1')
                                canvas.DrawRect(SKRect.Create(x + column * unit, y + row * unit, unit, unit), paint);
                x += unit * (GlyphWidth + 1);
            }
        }

        private static SKEncodedImageFormat Format(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".jpg":
                case ".jpeg": return SKEncodedImageFormat.Jpeg;
                case ".webp": return SKEncodedImageFormat.Webp;
                default: return SKEncodedImageFormat.Png;
            }
        }
    }
}
