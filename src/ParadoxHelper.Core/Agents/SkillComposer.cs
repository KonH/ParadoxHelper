using System.Text.Json;

namespace ParadoxHelper.Core.Agents;

/// <summary>Merges <c>shared/&lt;skill&gt;</c> with <c>agents/&lt;agent&gt;/&lt;skill&gt;</c> into one folder per skill and tracks which folders it owns.</summary>
public static class SkillComposer
{
    private const string Manifest = ".paradox-helper-skills.json";

    private readonly record struct CompositionPlan(
        string[] Skills, Dictionary<string, string> Files, string[] Previous);

    private static string[] OwnedSkills(string destination)
    {
        var manifest = Path.Combine(destination, Manifest);
        var names = File.Exists(manifest)
            ? JsonSerializer.Deserialize<string[]>(File.ReadAllText(manifest)) ?? throw new InvalidDataException("Invalid skill ownership manifest.")
            : [];
        foreach (var name in names)
            if (Path.GetFileName(name) != name || string.IsNullOrWhiteSpace(name) || name is "." or "..")
                throw new InvalidDataException("Invalid skill name in ownership manifest.");
        return names;
    }

    public static void Validate(string source, string agent, string destination) => Plan(source, agent, destination);

    public static void Compose(string source, string agent, string destination)
    {
        var plan = Plan(source, agent, destination);
        Directory.CreateDirectory(destination);
        WriteManifest(destination, plan.Previous.Concat(plan.Skills).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        foreach (var skill in plan.Previous)
        {
            var target = Path.Combine(destination, skill);
            if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
        }
        foreach (var (relative, file) in plan.Files)
        {
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        WriteManifest(destination, plan.Skills);
    }

    private static CompositionPlan Plan(string source, string agent, string destination)
    {
        var shared = Path.Combine(source, "shared");
        var wrappers = Path.Combine(source, "agents", agent);
        if (!Directory.Exists(shared) || !Directory.Exists(wrappers))
            throw new DirectoryNotFoundException($"Skills require shared/ and agents/{agent}/ directories.");
        var skills = Directory.GetDirectories(shared).Concat(Directory.GetDirectories(wrappers))
            .Select(Path.GetFileName).Cast<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var skill in skills)
        foreach (var root in new[] { shared, wrappers })
        {
            var folder = Path.Combine(root, skill);
            if (!Directory.Exists(folder)) continue;
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                var relative = Path.Combine(skill, Path.GetRelativePath(folder, file));
                if (!files.TryAdd(relative, file)) throw new InvalidOperationException($"Skill composition conflict: {relative}");
            }
        }
        var previous = OwnedSkills(destination);
        foreach (var skill in skills)
        {
            var target = Path.Combine(destination, skill);
            if ((Directory.Exists(target) || File.Exists(target)) && !previous.Contains(skill, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Skill destination is not owned by ParadoxHelper: {target}");
        }
        return new CompositionPlan(skills, files, previous);
    }

    private static void WriteManifest(string destination, string[] skills)
    {
        var staging = Path.Combine(destination, $"{Manifest}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(staging, JsonSerializer.Serialize(skills));
            File.Move(staging, Path.Combine(destination, Manifest), overwrite: true);
        }
        finally { if (File.Exists(staging)) File.Delete(staging); }
    }

    public static void Remove(string destination)
    {
        foreach (var name in OwnedSkills(destination))
        {
            var path = Path.Combine(destination, name);
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        var manifest = Path.Combine(destination, Manifest);
        if (File.Exists(manifest)) File.Delete(manifest);
    }
}
