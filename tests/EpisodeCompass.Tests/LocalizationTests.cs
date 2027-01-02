using System.Text.Json;
using System.Text.RegularExpressions;
using Jint;
using Xunit;

namespace EpisodeCompass.Tests;

/// <summary>Runs the real control-panel localization module and catalogs in a JavaScript engine.</summary>
public class LocalizationTests
{
    private static readonly string Configuration = Path.Combine(RepositoryRoot(), "src", "EpisodeCompass", "Configuration");
    private static readonly string[] PageLanguages = { "en", "de", "ja" };

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "src", "EpisodeCompass", "EpisodeCompass.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    // A minimal AMD define: the module is whatever the factory returns, or the object passed directly.
    private static Engine Load()
    {
        var engine = new Engine();
        engine.Execute("var modules = []; function define(a, b) { modules.push(typeof a === 'function' ? a() : typeof b === 'function' ? b() : a); }");
        engine.Execute(File.ReadAllText(Path.Combine(Configuration, "Localization", "localization.js")));
        engine.Execute("var l10n = modules[0];");
        foreach (var language in new[] { "de", "ja" })
        {
            engine.Execute(File.ReadAllText(Path.Combine(Configuration, "Catalogs", language + ".js")));
            engine.Execute("var " + language + " = modules[modules.length - 1];");
        }
        engine.Execute("var en = {};");
        return engine;
    }

    private static string Run(Engine engine, string script) => engine.Evaluate(script).ToString();

    [Theory]
    [InlineData("de", "de")]
    [InlineData("de-CH", "de")]
    [InlineData("de_AT", "de")]
    [InlineData("ja", "ja")]
    [InlineData("ja-JP", "ja")]
    [InlineData("en-GB", "en")]
    [InlineData("fr", "en")]
    [InlineData("pt-BR", "en")]
    public void ResolvesThePageLanguage(string locale, string expected)
    {
        Assert.Equal(expected, Run(Load(), "l10n.resolveLocale('" + locale + "', ['en', 'de', 'ja'])"));
    }

    [Fact]
    public void FollowsTheEmbyDisplayLanguage()
    {
        var engine = Load();
        Assert.Equal("ja-jp", Run(engine, "l10n.currentLocale({ getCurrentLocale: function () { return 'ja_JP'; } })"));
    }

    [Fact]
    public void UnsupportedLanguagesGetALocalizedNoticeInEnglishFallback()
    {
        var engine = Load();
        var french = Run(engine, "l10n.missingTranslationNotice('fr-CA', 'EpisodeCompass')");
        Assert.Contains("EpisodeCompass", french);
        Assert.Contains("anglais", french);
        Assert.DoesNotContain("{product}", french);
        Assert.Contains("English", Run(engine, "l10n.missingTranslationNotice('xx', 'EpisodeCompass')"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("ja")]
    public void CatalogsAreValid(string language)
    {
        var engine = Load();
        engine.Execute("l10n.validateCatalog(" + language + ");");
        Assert.Equal("true", Run(engine, "typeof l10n.createContext(" + language + ", '" + language + "').text === 'function'"));
    }

    [Fact]
    public void RejectsMismatchedPlaceholders()
    {
        var engine = Load();
        Assert.Equal("true", Run(engine,
            "(function () { try { l10n.validateCatalog({ 'Scan {name}': 'Scannen {title}' }); return false; } catch (e) { return true; } })()"));
        Assert.Equal("true", Run(engine,
            "(function () { try { l10n.validateCatalog({ 'Scan {name}': '' }); return false; } catch (e) { return true; } })()"));
    }

    [Fact]
    public void TranslatesServerSentencesByTemplate()
    {
        var engine = Load();
        engine.Execute("var c = l10n.createContext(de, 'de');");
        Assert.Equal("TVmaze hat keine Sendung mit der ID 82.", Run(engine, "c.message('TVmaze has no show with ID 82.')"));
        Assert.Equal("Something new.", Run(engine, "c.message('Something new.')"));
        Assert.Equal("Staffel 2", Run(engine, "c.text('Season {number}', { number: 2 })"));
    }

    [Fact]
    public void PageScriptParses()
    {
        // The factory is not run: it needs a browser. This only catches syntax errors.
        var engine = new Engine();
        engine.Execute("var loaded = false; function define(deps, factory) { loaded = typeof factory === 'function'; }");
        engine.Execute(File.ReadAllText(Path.Combine(Configuration, "configPage.js")));
        Assert.Equal("true", Run(engine, "loaded"));
    }

    [Theory]
    [InlineData("de")]
    [InlineData("ja")]
    public void CatalogsCoverEveryPageString(string language)
    {
        var catalog = ReadCatalog(language);
        var missing = PageStrings().Where(s => !catalog.ContainsKey(s)).ToList();
        Assert.True(missing.Count == 0, "Missing from " + language + ": " + string.Join(" | ", missing));
    }

    private static Dictionary<string, string> ReadCatalog(string language)
    {
        var text = File.ReadAllText(Path.Combine(Configuration, "Catalogs", language + ".js")).Trim();
        Assert.StartsWith("define(", text);
        Assert.EndsWith(");", text);
        var json = text.Substring("define(".Length, text.Length - "define(".Length - 2);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(json)!;
    }

    // Literal t('...') calls and label maps in the page script, and data-l10n text and attributes in the markup.
    private static HashSet<string> PageStrings()
    {
        var strings = new HashSet<string>(StringComparer.Ordinal);
        string Unescape(string literal) =>
            JsonSerializer.Deserialize<string>("\"" + literal.Replace("\\'", "'").Replace("\"", "\\\"") + "\"")!;
        var script = File.ReadAllText(Path.Combine(Configuration, "configPage.js"));
        foreach (Match call in Regex.Matches(script, @"\bt\('((?:[^'\\]|\\.)*)'"))
            strings.Add(Unescape(call.Groups[1].Value));
        foreach (Match map in Regex.Matches(script, @"var (?:stateLabels|airingLabels|kindLabels|emptyMessages|scanStates|sourceNames|sourceHelp|sourceOnly) = \{([\s\S]*?)\};"))
            foreach (Match value in Regex.Matches(map.Groups[1].Value, @":\s*'((?:[^'\\]|\\.)*)'"))
                strings.Add(Unescape(value.Groups[1].Value));
        var markup = File.ReadAllText(Path.Combine(Configuration, "configPage.html"));
        foreach (Match element in Regex.Matches(markup, @"<\w+[^>]*\sdata-l10n(?=[\s>])[^>]*>([^<]*)<"))
            strings.Add(element.Groups[1].Value.Trim());
        foreach (Match tag in Regex.Matches(markup, @"<\w+[^>]*\sdata-l10n-attrs=""([^""]*)""[^>]*>"))
            foreach (var attribute in tag.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var value = Regex.Match(tag.Value, @"\s" + attribute + @"=""([^""]*)""");
                if (value.Success) strings.Add(value.Groups[1].Value);
            }
        Assert.True(strings.Count > 200);
        return strings;
    }
}
