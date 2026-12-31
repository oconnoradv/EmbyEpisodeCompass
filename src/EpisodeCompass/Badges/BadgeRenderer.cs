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
            ['?'] = "M.2 1.4C.6 .4 1.2 0 2 0C3.2 0 4 .7 4 1.7C4 3 2 2.8 2 4.2M2 5.9V6"
        };

        private static readonly SKColor MissingColor = new SKColor(0xE5, 0x48, 0x4D);
        private static readonly SKColor UpcomingColor = new SKColor(0x3B, 0x82, 0xF6);
        // The same blue as upcoming: both mean more is coming.
        private static readonly SKColor ContinuingColor = UpcomingColor;
        private static readonly SKColor EndedColor = new SKColor(0x9C, 0xA3, 0xAF);

        public static void Render(string inputFile, string outputFile, BadgeSpec spec)
        {
            // Emby's SkiaSharp may have a vulnerable WebP decoder (CVE-2023-4863), and it picks the decoder by
            // content, so only real JPEG and PNG files are passed to it. Others keep their original artwork.
            if (!IsJpegOrPng(inputFile))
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

        private static bool IsJpegOrPng(string file)
        {
            var header = new byte[8];
            int read;
            using (var stream = File.OpenRead(file)) read = stream.Read(header, 0, header.Length);
            var jpeg = read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;
            var png = read == 8 && header.SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
            return jpeg || png;
        }

        private static void Draw(SKCanvas canvas, int width, int height, BadgeSpec spec)
        {
            var lines = new List<Tuple<string, SKColor>>();
            var suffix = spec.Stale ? " ?" : "";
            if (spec.Missing > 0) lines.Add(Tuple.Create(Count(spec.Missing) + " MISSING" + suffix, MissingColor));
            if (spec.Upcoming > 0) lines.Add(Tuple.Create(Count(spec.Upcoming) + " UPCOMING" + suffix, UpcomingColor));
            if (spec.Airing != null)
                lines.Add(Tuple.Create(spec.Airing + suffix, spec.Airing == "ENDED" ? EndedColor : ContinuingColor));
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
                using (var accent = new SKPaint { Color = line.Item2, IsAntialias = true })
                    canvas.DrawRoundRect(SKRect.Create(unit * 7, top, unit * 2.6f, unit * RowHeight), unit * 1.3f, unit * 1.3f, accent);
                DrawText(canvas, line.Item1, unit * 14, top + unit * 1.5f, unit);
                top += unit * RowSpacing;
            }
        }

        private static string Count(int value) => value > 999 ? "999" : value.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static void DrawText(SKCanvas canvas, string text, float x, float y, float unit)
        {
            using (var paint = new SKPaint
            {
                Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = unit * 1.05f,
                StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round
            })
                foreach (var character in text)
                {
                    if (!Glyphs.TryGetValue(character, out var glyph))
                    {
                        x += unit * 3;
                        continue;
                    }
                    using (var path = SKPath.ParseSvgPathData(glyph))
                    {
                        path.Transform(SKMatrix.CreateScale(unit, unit).PostConcat(SKMatrix.CreateTranslation(x, y)));
                        canvas.DrawPath(path, paint);
                    }
                    x += unit * (character == 'I' ? 1.9f : 5.9f);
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
