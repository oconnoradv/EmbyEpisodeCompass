using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace EpisodeCompass.Core
{
    /// <summary>The plugin's own recent events, kept in memory so a problem report can include them.</summary>
    public sealed class DiagnosticLog
    {
        private const int Capacity = 50;
        private const int MaxLineLength = 300;
        private readonly Queue<string> lines = new Queue<string>();

        public void Add(string level, string message)
        {
            // Stack traces are dropped: the first line names the failure.
            var first = (message ?? "").Split('\r', '\n')[0];
            if (first.Length > MaxLineLength) first = first.Substring(0, MaxLineLength);
            var line = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture) + " " + level + " " + first;
            lock (lines)
            {
                lines.Enqueue(line);
                while (lines.Count > Capacity) lines.Dequeue();
            }
        }

        public IReadOnlyList<string> Read()
        {
            lock (lines) return lines.ToList();
        }
    }

    public static class Redactor
    {
        private static readonly (Regex Pattern, string Replacement)[] Rules =
        {
            (Rule(@"\b[a-z][a-z0-9+.-]*://[^\s""'<>]+"), "[URL]"),
            (Rule(@"[\w.+-]+@[\w-]+(\.[\w-]+)+"), "[email]"),
            // Paths may contain spaces, so everything up to a quote or line end is removed.
            (Rule(@"(\b[A-Za-z]:\\|\\\\)[^""'<>|\r\n]*"), "[path]"),
            (Rule(@"(?<![\w.\]])/(?:home|Users|config|mnt|media|var|tmp|opt|srv|volume\d*|data|share)\b[^""'<>|\r\n]*"), "[path]"),
            (Rule(@"\b(\d{1,3}\.){3}\d{1,3}(:\d+)?\b"), "[address]"),
            (Rule(@"\b(?=[\w.-]*[a-z])[a-z0-9-]+(\.[a-z0-9-]+)*:\d{2,5}\b"), "[address]"),
            (Rule(@"\b(gh[pousr]_\w{20,}|github_pat_\w{20,})\b"), "[credential]"),
            (Rule(@"((api[-_ ]?key|token|password|secret)[""']?\s*[:=]\s*[""']?)[^\s""',;&}]+"), "$1[credential]"),
            (Rule(@"\b(Bearer|Basic)\s+[A-Za-z0-9+/_=.-]{8,}"), "$1 [credential]"),
            (Rule(@"\b[0-9a-f]{8}-?([0-9a-f]{4}-?){3}[0-9a-f]{12}\b"), "[id]")
        };

        private static Regex Rule(string pattern) => new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Removes the given private values first, then anything that looks like an address, path or credential.</summary>
        public static string Clean(string text, IEnumerable<string> privateValues, string replacement = "[redacted]")
        {
            text = text ?? "";
            foreach (var value in privateValues.Where(v => !string.IsNullOrWhiteSpace(v)).OrderByDescending(v => v.Length))
                text = Regex.Replace(text, @"(?<!\w)" + Regex.Escape(value) + @"(?!\w)", replacement,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            foreach (var rule in Rules) text = rule.Pattern.Replace(text, rule.Replacement);
            return text;
        }
    }

    public sealed class IssueDraft
    {
        public string Title { get; set; }
        public string Body { get; set; }
        public string Url { get; set; }
    }

    /// <summary>Builds a prefilled GitHub issue. Nothing is submitted; the administrator reviews and sends it.</summary>
    public static class IssueDraftBuilder
    {
        public const string Repository = "oconnoradv/EmbyEpisodeCompass";
        public const int MaxUrlLength = 6000;

        /// <param name="description">Already redacted.</param>
        /// <param name="details">Version and status lines, already redacted.</param>
        /// <param name="log">Already redacted, oldest first. Ignored for enhancement requests.</param>
        public static IssueDraft Build(bool enhancement, string description, IReadOnlyList<string> details, IReadOnlyList<string> log)
        {
            description = (description ?? "").Trim();
            var firstLine = description.Split('\r', '\n')[0];
            var title = (enhancement ? "Enhancement: " : "Problem: ") +
                (firstLine.Length == 0 ? "(add a title)" : Cut(firstLine, 70));
            var lines = enhancement ? new List<string>() : log.Select(l => l.Replace("```", "'''")).ToList();

            while (true)
            {
                var body = "## " + (enhancement ? "Requested enhancement" : "What happened") + "\n\n" + description +
                    "\n\n## Environment\n\n" + string.Join("\n", details.Select(d => "- " + d));
                if (lines.Count > 0) body += "\n\n## Recent plugin log\n\n```\n" + string.Join("\n", lines) + "\n```";
                var url = "https://github.com/" + Repository + "/issues/new?labels=" + (enhancement ? "enhancement" : "bug") +
                    "&title=" + Uri.EscapeDataString(title) + "&body=" + Uri.EscapeDataString(body);
                if (url.Length <= MaxUrlLength) return new IssueDraft { Title = title, Body = body, Url = url };
                // The oldest log lines go first, then the end of a very long description.
                if (lines.Count > 0) lines.RemoveAt(0);
                else description = Cut(description, description.Length * 3 / 4);
            }
        }

        private static string Cut(string text, int length)
        {
            if (text.Length <= length) return text;
            if (length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
            return text.Substring(0, length) + "\u2026";
        }
    }
}
