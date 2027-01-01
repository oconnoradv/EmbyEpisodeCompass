using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SkiaSharp;

namespace EpisodeCompass.Badges
{
    /// <summary>
    /// Draws a banner along the bottom of a poster. Lettering is stroked from built-in vector outlines so
    /// rendering does not depend on server fonts.
    /// </summary>
    internal static class BadgeRenderer
    {
        private const float RowHeight = 9;
        private const float RowSpacing = 11.5f;

        // SVG path data on a 4 wide by 6 tall grid.
        private static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
        {
            ['0'] = "M2 0C.6 0 0 1.2 0 3C0 4.8 .6 6 2 6C3.4 6 4 4.8 4 3C4 1.2 3.4 0 2 0Z",
            ['1'] = "M.8 1.4L2.6 0V6",
            ['2'] = "M.2 1.4C.6 .4 1.2 0 2 0C3.2 0 4 .7 4 1.7C4 3 2 4 0 6H4",
            ['3'] = "M.3 .8C.8 .3 1.3 0 2 0C3.1 0 3.8 .6 3.8 1.5C3.8 2.4 3 2.9 1.8 2.9C3.1 2.9 4 3.5 4 4.4C4 5.4 3.1 6 2 6C1.2 6 .6 5.7 .2 5.2",
            ['4'] = "M3 6V0L0 4.2H4",
            ['5'] = "M3.6 0H.6L.3 2.8C.8 2.4 1.4 2.2 2.1 2.2C3.2 2.2 4 3 4 4.1C4 5.2 3.1 6 2 6C1.2 6 .6 5.7 .2 5.2",
            ['6'] = "M3.4 .2C1.2 .4 0 2 0 4C0 5.2 .8 6 2 6C3.2 6 4 5.2 4 4.1C4 3 3.2 2.3 2 2.3C1 2.3 .4 3 .1 3.8",
            ['7'] = "M0 0H4L1.4 6",
            ['8'] = "M2 0C.9 0 .3 .6 .3 1.45C.3 2.3 1 2.85 2 2.85C3 2.85 3.7 2.3 3.7 1.45C3.7 .6 3.1 0 2 0Z" +
                "M2 2.85C.8 2.85 0 3.5 0 4.4C0 5.4 .9 6 2 6C3.1 6 4 5.4 4 4.4C4 3.5 3.2 2.85 2 2.85Z",
            ['9'] = "M.6 5.8C2.8 5.6 4 4 4 2C4 .8 3.2 0 2 0C.8 0 0 .8 0 1.9C0 3 .8 3.7 2 3.7C3 3.7 3.6 3 3.9 2.2",
            ['C'] = "M3.8 .9C3.3 .3 2.7 0 2.1 0C.8 0 0 1.2 0 3C0 4.8 .8 6 2.1 6C2.7 6 3.3 5.7 3.8 5.1",
            ['D'] = "M0 0V6H1.8C3.2 6 4 4.8 4 3C4 1.2 3.2 0 1.8 0Z",
            ['E'] = "M3.6 0H0V6H3.6M0 3H2.8",
            ['T'] = "M0 0H4M2 0V6",
            ['G'] = "M3.8 .9C3.3 .3 2.7 0 2.1 0C.8 0 0 1.2 0 3C0 4.8 .8 6 2.2 6C3 6 3.6 5.7 4 5.2V3.2H2.3",
            ['I'] = "M0 0V6",
            ['M'] = "M0 6V0L2 3L4 0V6",
            ['N'] = "M0 6V0L4 6V0",
            ['O'] = "M2 0C.6 0 0 1.2 0 3C0 4.8 .6 6 2 6C3.4 6 4 4.8 4 3C4 1.2 3.4 0 2 0Z",
            ['P'] = "M0 6V0H2.2C3.4 0 4 .7 4 1.7C4 2.7 3.4 3.4 2.2 3.4H0",
            ['S'] = "M3.8 .8C3.3 .2 2.7 0 2 0C1 0 .2 .6 .2 1.5C.2 3.4 4 2.6 4 4.5C4 5.4 3.1 6 2 6C1.2 6 .5 5.7 .1 5.1",
            ['U'] = "M0 0V4C0 5.2 .8 6 2 6C3.2 6 4 5.2 4 4V0",
            ['?'] = "M.2 1.4C.6 .4 1.2 0 2 0C3.2 0 4 .7 4 1.7C4 3 2 2.8 2 4.2M2 5.9V6",
            // Added for the German words FEHLEND, KOMMEND, LAUFEND and BEENDET.
            ['A'] = "M0 6L2 0L4 6M.7 4H3.3",
            ['B'] = "M0 3H2.2C3.3 3 4 3.6 4 4.5C4 5.4 3.3 6 2.2 6H0V0H2C3 0 3.6 .6 3.6 1.5C3.6 2.4 3 3 2.2 3",
            ['F'] = "M3.6 0H0V6M0 3H2.8",
            ['H'] = "M0 0V6M4 0V6M0 3H4",
            ['K'] = "M0 0V6M3.8 0L0 4M1.3 2.7L4 6",
            ['L'] = "M0 0V6H3.6"
        };

        private const float Gap = 2.4f;
        private const float Margin = 14;
        private const float RightMargin = 6;

        private static readonly SKColor MissingColor = new SKColor(0xE5, 0x48, 0x4D);
        private static readonly SKColor UpcomingColor = new SKColor(0x3B, 0x82, 0xF6);
        // The same blue as upcoming: both mean more is coming.
        private static readonly SKColor ContinuingColor = UpcomingColor;
        private static readonly SKColor EndedColor = new SKColor(0x9C, 0xA3, 0xAF);

        public static void Render(string inputFile, string outputFile, BadgeSpec spec)
        {
            // Emby's SkiaSharp may have a vulnerable WebP decoder (CVE-2023-4863), and it picks the decoder by
            // content, so only real JPEG and PNG files are passed to it. Others keep their original artwork.
            if (!ArtworkFormat.CanBadge(ArtworkFormat.Detect(inputFile)))
            {
                File.Copy(inputFile, outputFile, true);
                return;
            }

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

        private sealed class Line
        {
            public string Count;
            public BadgeWord Word;
            public SKColor Color;
        }

        private static void Draw(SKCanvas canvas, int width, int height, BadgeSpec spec)
        {
            var words = spec.Words ?? new BadgeWordSet(BadgeLanguages.English);
            var lines = new List<Line>();
            if (spec.Missing > 0) lines.Add(new Line { Count = Count(spec.Missing), Word = words[BadgeLanguages.Missing], Color = MissingColor });
            if (spec.Upcoming > 0) lines.Add(new Line { Count = Count(spec.Upcoming), Word = words[BadgeLanguages.Upcoming], Color = UpcomingColor });
            if (spec.Airing == BadgeSpec.Continuing) lines.Add(new Line { Word = words[BadgeLanguages.Continuing], Color = ContinuingColor });
            if (spec.Airing == BadgeSpec.Ended) lines.Add(new Line { Word = words[BadgeLanguages.Ended], Color = EndedColor });
            DrawLines(canvas, width, height, lines, spec.Stale);
        }

        /// <summary>All four words on a plain background, as the settings page previews them.</summary>
        public static byte[] Preview(BadgeWordSet words, int width = 300, int height = 450)
        {
            using (var surface = SKSurface.Create(new SKImageInfo(width, height)))
            {
                var canvas = surface.Canvas;
                canvas.Clear(new SKColor(0x4A, 0x55, 0x68));
                DrawLines(canvas, width, height, new List<Line>
                {
                    new Line { Count = "3", Word = words[BadgeLanguages.Missing], Color = MissingColor },
                    new Line { Count = "2", Word = words[BadgeLanguages.Upcoming], Color = UpcomingColor },
                    new Line { Word = words[BadgeLanguages.Continuing], Color = ContinuingColor },
                    new Line { Word = words[BadgeLanguages.Ended], Color = EndedColor }
                }, false);
                canvas.Flush();
                using (var image = surface.Snapshot())
                using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                    return data.ToArray();
            }
        }

        private static void DrawLines(SKCanvas canvas, int width, int height, List<Line> lines, bool stale)
        {
            if (lines.Count == 0) return;
            var unit = Math.Min(width / 100f, height / 100f);
            var top = height - height * 0.02f - unit * (4.5f + RowHeight + RowSpacing * (lines.Count - 1));

            var fadeTop = top - unit * 16;
            using (var shader = SKShader.CreateLinearGradient(new SKPoint(0, fadeTop), new SKPoint(0, top + unit * 4),
                new[] { SKColors.Black.WithAlpha(0), SKColors.Black.WithAlpha(0xE6) }, null, SKShaderTileMode.Clamp))
            using (var shade = new SKPaint { Shader = shader })
                canvas.DrawRect(SKRect.Create(0, fadeTop, width, height - fadeTop), shade);

            foreach (var line in lines)
            {
                var rtl = line.Word.RightToLeft;
                var accentX = rtl ? width - unit * (7 + 2.6f) : unit * 7;
                using (var accent = new SKPaint { Color = line.Color, IsAntialias = true })
                    canvas.DrawRoundRect(SKRect.Create(accentX, top, unit * 2.6f, unit * RowHeight), unit * 1.3f, unit * 1.3f, accent);

                // Units from here on; a word too long for the poster shrinks around the middle of its row.
                var countWidth = line.Count == null ? 0 : Measure(line.Count) + Gap;
                var staleWidth = stale ? Gap + 4 : 0;
                var wordWidth = line.Word.Stroked != null ? Measure(line.Word.Stroked)
                    : line.Word.Width * 9f / WordBitmap.Height;
                var room = width / unit - Margin - RightMargin - countWidth - staleWidth;
                var scale = Math.Max(0.25f, Math.Min(1, room / Math.Max(wordWidth, 0.01f)));
                var y = top + unit * 1.5f;
                float Place(float x, float w) => rtl ? x - w : x;

                var cursor = rtl ? width - unit * Margin : unit * Margin;
                var step = rtl ? -1 : 1;
                if (line.Count != null)
                {
                    DrawText(canvas, line.Count, Place(cursor, unit * (countWidth - Gap)), y, unit);
                    cursor += step * unit * countWidth;
                }
                var wordX = Place(cursor, unit * wordWidth * scale);
                if (line.Word.Stroked != null)
                    DrawText(canvas, line.Word.Stroked, wordX, y + unit * 3 * (1 - scale), unit * scale);
                else DrawMask(canvas, line.Word, wordX, y + unit * (3 - 4.5f * scale), unit * scale);
                cursor += step * unit * (wordWidth * scale + Gap);
                if (stale) DrawText(canvas, "?", Place(cursor, unit * 4), y, unit);
                top += unit * RowSpacing;
            }
        }

        private static void DrawMask(SKCanvas canvas, BadgeWord word, float x, float y, float unit)
        {
            var info = new SKImageInfo(word.Width, WordBitmap.Height, SKColorType.Alpha8, SKAlphaType.Premul);
            using (var data = SKData.CreateCopy(word.Coverage))
            using (var image = SKImage.FromPixels(info, data, word.Width))
            using (var paint = new SKPaint { Color = SKColors.White, IsAntialias = true, FilterQuality = SKFilterQuality.High })
            {
                if (image == null) return;
                canvas.DrawImage(image, SKRect.Create(x, y, unit * word.Width * 9f / WordBitmap.Height, unit * 9), paint);
            }
        }

        private static string Count(int value) => value > 999 ? "999" : value.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // Width in units of stroke lettering, without the spacing after the last letter.
        private static float Measure(string text)
        {
            var width = 0f;
            foreach (var character in text) width += Advance(character);
            return Math.Max(0, width - 1.9f);
        }

        /// <summary>Whether the built-in lettering has every letter of the text.</summary>
        internal static bool CanStroke(string text) => text.All(c => c == ' ' || Glyphs.ContainsKey(c));

        private static float Advance(char character) =>
            !Glyphs.ContainsKey(character) ? 3 : character == 'I' ? 1.9f : 5.9f;

        private static void DrawText(SKCanvas canvas, string text, float x, float y, float unit)
        {
            using (var paint = new SKPaint
            {
                Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = unit * 1.05f,
                StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round
            })
                foreach (var character in text)
                {
                    if (Glyphs.TryGetValue(character, out var glyph))
                        using (var path = SKPath.ParseSvgPathData(glyph))
                        {
                            path.Transform(SKMatrix.CreateScale(unit, unit).PostConcat(SKMatrix.CreateTranslation(x, y)));
                            canvas.DrawPath(path, paint);
                        }
                    x += unit * Advance(character);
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
