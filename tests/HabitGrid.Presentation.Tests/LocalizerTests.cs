using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Templates;

namespace HabitGrid.Presentation.Tests;

public sealed class LocalizerTests
{
    [Theory]
    [InlineData("vi", "vi", "Hôm nay")]
    [InlineData("en", "en", "Today")]
    [InlineData("ja", "ja", "今日")]
    [InlineData("ko", "ko", "오늘")]
    [InlineData("ja-JP", "ja", "今日")]
    [InlineData("ko-KR", "ko", "오늘")]
    [InlineData("fr", "vi", "Hôm nay")]
    public void SetLanguage_ResolvesExpectedCultureAndStrings(string input, string expectedCode, string expectedToday)
    {
        var loc = new Localizer();
        loc.SetLanguage(input);

        loc.Language.Should().Be(expectedCode);
        loc["nav.today"].Should().Be(expectedToday);
    }

    [Fact]
    public void SetLanguage_RaisesLanguageChanged_OnlyWhenChanged()
    {
        var loc = new Localizer();
        var events = 0;
        loc.LanguageChanged += (_, _) => events++;

        loc.SetLanguage("vi");
        events.Should().Be(0);

        loc.SetLanguage("ja");
        loc.SetLanguage("ja-JP");
        loc.SetLanguage("ko");
        events.Should().Be(2);
    }

    [Fact]
    public void AllFourResxFiles_HaveIdenticalKeys_NonEmptyValues_AndMatchingPlaceholders()
    {
        var root = FindRepoRoot();
        var dir = Path.Combine(root, "src", "HabitGrid.Presentation", "Resources");
        var files = new[]
        {
            ("vi", Path.Combine(dir, "Strings.resx")),
            ("en", Path.Combine(dir, "Strings.en.resx")),
            ("ja", Path.Combine(dir, "Strings.ja.resx")),
            ("ko", Path.Combine(dir, "Strings.ko.resx"))
        };

        var maps = files.ToDictionary(f => f.Item1, f => ReadResx(f.Item2));
        var baseline = maps["vi"];
        baseline.Should().NotBeEmpty();

        foreach (var (lang, map) in maps)
        {
            map.Keys.Should().BeEquivalentTo(baseline.Keys, $"file {lang} must have the exact same keys as vi");

            foreach (var (key, val) in map)
            {
                val.Should().NotBeNullOrWhiteSpace($"key '{key}' in {lang} must not be empty");
                Placeholders(val).Should().BeEquivalentTo(Placeholders(baseline[key]), $"placeholders for '{key}' in {lang} must match vi");
            }
        }
    }

    [Fact]
    public void HabitTemplate_NonVietnamese_FallsBackToEnglish()
    {
        var template = HabitTemplates.All[0];
        template.Name("vi").Should().Be(template.NameVi);
        template.Name("en").Should().Be(template.NameEn);
        template.Name("ja").Should().Be(template.NameEn);
        template.Name("ko").Should().Be(template.NameEn);
    }

    [Theory]
    [InlineData("en", 0, "0 days")]
    [InlineData("en", 1, "1 day")]
    [InlineData("en", 2, "2 days")]
    [InlineData("en", 7, "7 days")]
    [InlineData("vi", 1, "1 ngày")]
    [InlineData("vi", 3, "3 ngày")]
    [InlineData("ja", 1, "1日")]
    [InlineData("ko", 1, "1일")]
    public void FormatDays_UsesSingularAndPluralCorrectly(string language, int count, string expected)
    {
        var loc = new Localizer();
        loc.SetLanguage(language);

        loc.FormatDays(count).Should().Be(expected);
    }

    [Theory]
    [InlineData("en", 0, "❄ 0 freezes")]
    [InlineData("en", 1, "❄ 1 freeze")]
    [InlineData("en", 2, "❄ 2 freezes")]
    [InlineData("vi", 0, "❄ 0 freeze")]
    [InlineData("vi", 1, "❄ 1 freeze")]
    [InlineData("ja", 1, "❄ フリーズ 1")]
    [InlineData("ko", 1, "❄ 프리즈 1")]
    public void FormatFreezes_UsesSingularAndPluralCorrectly(string language, int count, string expected)
    {
        var loc = new Localizer();
        loc.SetLanguage(language);

        loc.FormatFreezes(count).Should().Be(expected);
    }

    [Theory]
    [InlineData("en", 1, "streak.week", "streak.weeks", "1 week")]
    [InlineData("en", 2, "streak.week", "streak.weeks", "2 weeks")]
    [InlineData("en", 1, "streak.month", "streak.months", "1 month")]
    [InlineData("en", 3, "streak.month", "streak.months", "3 months")]
    [InlineData("en", 1, "quit.clean.one", "quit.clean", "1 day clean")]
    [InlineData("en", 5, "quit.clean.one", "quit.clean", "5 days clean")]
    public void Plural_SelectsSingularForOneAndPluralOtherwise(
        string language, int count, string singularKey, string pluralKey, string expected)
    {
        var loc = new Localizer();
        loc.SetLanguage(language);

        loc.Plural(count, singularKey, pluralKey).Should().Be(expected);
    }

    private static Dictionary<string, string> ReadResx(string path)
    {
        File.Exists(path).Should().BeTrue($"missing resx file: {path}");
        var doc = XDocument.Load(path);
        return doc.Root!
            .Elements("data")
            .ToDictionary(
                e => (string)e.Attribute("name")!,
                e => (string?)e.Element("value") ?? string.Empty);
    }

    private static IReadOnlyList<string> Placeholders(string text) =>
        Regex.Matches(text, @"\{[0-9a-zA-Z_:]+\}").Select(m => m.Value).OrderBy(v => v).ToList();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "HabitGrid.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("HabitGrid.sln not found.");
    }
}
