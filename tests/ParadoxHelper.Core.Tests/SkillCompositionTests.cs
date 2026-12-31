using ParadoxHelper.Core.Agents;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ParadoxHelper.Core.Tests;

public sealed class SkillCompositionTests : IDisposable
{
    private static readonly string[] AllowedEu5Tools =
    [
        "eu5_get_status", "eu5_get_country_overview", "eu5_get_finances", "eu5_get_military",
        "eu5_get_diplomacy", "eu5_get_wars", "eu5_get_estates", "eu5_get_market",
        "eu5_get_recent_events", "eu5_compare_saves", "eu5_find_country", "eu5_great_power_gap",
        "eu5_weakest_enemies", "eu5_best_trades", "eu5_best_export_production",
        "eu5_best_import_production"
    ];

    private readonly string destination = Directory.CreateTempSubdirectory("paradox-skill-compose-").FullName;

    [Theory]
    [InlineData("claude")]
    [InlineData("codex")]
    public void RepoEu5AdvisorComposesWithValidFrontmatterLinksAndTools(string agent)
    {
        SkillComposer.Compose(RepoSkills.Directory(), agent, destination);
        var skill = Path.Combine(destination, "eu5-advisor");
        var skillMd = Path.Combine(skill, "SKILL.md");
        Assert.True(File.Exists(skillMd));
        Assert.True(File.Exists(Path.Combine(skill, "GUIDE.md")));

        var files = Directory.GetFiles(skill, "*", SearchOption.AllDirectories);
        Assert.True(CountLines(Path.Combine(skill, "GUIDE.md")) <= 150);
        foreach (var file in files)
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}references{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                Assert.True(CountLines(file) <= 80, file);
            var text = File.ReadAllText(file);
            foreach (Match match in MarkdownLink.Matches(text))
            {
                var target = match.Groups[1].Value.Trim();
                if (target.Length == 0 || target.StartsWith('#') || target.Contains("://", StringComparison.Ordinal)) continue;
                var path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, target.Split('#')[0]));
                Assert.True(File.Exists(path), $"{file} -> {target}");
            }
            foreach (Match match in Eu5Tool.Matches(text))
                Assert.Contains(match.Value, AllowedEu5Tools);
        }

        var body = File.ReadAllText(skillMd);
        Assert.StartsWith("---", body);
        var end = body.IndexOf("\n---", 3, StringComparison.Ordinal);
        Assert.True(end > 0);
        var yaml = body[3..end];
        Assert.Contains("name: eu5-advisor", yaml);
        Assert.Contains("description:", yaml);
        Assert.False(string.IsNullOrWhiteSpace(yaml.Split("description:", 2)[1].Trim()));
    }

    public void Dispose() => Directory.Delete(destination, true);

    private static int CountLines(string path) => File.ReadAllLines(path).Length;

    private static readonly Regex MarkdownLink = new(@"\[[^\]]*\]\(([^)]+)\)", RegexOptions.CultureInvariant);
    private static readonly Regex Eu5Tool = new(@"\beu5_[a-z0-9_]+\b", RegexOptions.CultureInvariant);
}

internal static class RepoSkills
{
    public static string Directory([CallerFilePath] string sourceFile = "")
    {
        for (var dir = Path.GetDirectoryName(sourceFile); dir is not null; dir = Path.GetDirectoryName(dir))
        {
            var skills = Path.Combine(dir, "skills");
            if (File.Exists(Path.Combine(dir, "ParadoxHelper.slnx")) &&
                System.IO.Directory.Exists(Path.Combine(skills, "shared")) &&
                System.IO.Directory.Exists(Path.Combine(skills, "agents")))
                return skills;
        }
        throw new DirectoryNotFoundException("Repository skills/ folder was not found.");
    }
}
