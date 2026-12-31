using System;
using System.Linq;
using EpisodeCompass.Core;
using Xunit;

namespace EpisodeCompass.Tests
{
    public class IssueReportTests
    {
        [Theory]
        [InlineData("could not reach http://sonarr.lan:8989/api/v3/series", "sonarr.lan")]
        [InlineData("connect to 192.168.1.20:8989 refused", "192.168")]
        [InlineData("connect to nas:8989 refused", "nas:8989")]
        [InlineData(@"cannot read C:\Users\someone\TV Shows\a.mkv", "someone")]
        [InlineData("cannot read /mnt/my media/tv/a.mkv", "my media")]
        [InlineData("apikey=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "aaaaaaaa")]
        public void RemovesAddressesPathsAndCredentials(string text, string secret)
        {
            Assert.DoesNotContain(secret, Redactor.Clean(text, Array.Empty<string>()));
        }

        [Fact]
        public void RemovesKnownPrivateValuesAndKeepsTimesAndMessages()
        {
            var cleaned = Redactor.Clean("2026-01-02 10:41:24Z WARN MyHost failed while scanning The Office",
                new[] { "myhost", "The Office" });
            Assert.Equal("2026-01-02 10:41:24Z WARN [redacted] failed while scanning [redacted]", cleaned);
        }

        [Fact]
        public void LongLogsKeepTheNewestLinesWithinTheUrlLimit()
        {
            var log = Enumerable.Range(1, 50).Select(i => "line " + i + " " + new string('x', 250)).ToList();
            var draft = IssueDraftBuilder.Build(false, "It broke\nmore detail", new[] { "EpisodeCompass 0.1.0" }, log);

            Assert.True(draft.Url.Length <= IssueDraftBuilder.MaxUrlLength);
            Assert.StartsWith("https://github.com/oconnoradv/EmbyEpisodeCompass/issues/new?", draft.Url);
            Assert.Equal("Problem: It broke", draft.Title);
            Assert.Contains("line 50 ", draft.Body);
            Assert.DoesNotContain("line 1 ", draft.Body);
        }

        [Fact]
        public void EnhancementRequestsOmitTheLogAndOversizedTextStillFits()
        {
            var draft = IssueDraftBuilder.Build(true, new string('é', 3000), new[] { "v" }, new[] { "secret log line" });

            Assert.True(draft.Url.Length <= IssueDraftBuilder.MaxUrlLength);
            Assert.DoesNotContain("secret log line", draft.Body);
        }
    }
}
