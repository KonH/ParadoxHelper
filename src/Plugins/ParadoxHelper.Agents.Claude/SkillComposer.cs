using System.Text.Json;

namespace ParadoxHelper.Agents.Claude;

public static class SkillComposer
{
    private const string Manifest = ".paradox-helper-skills.json";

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

    public static void Compose(string source, string destination)
    {
        var shared = Path.Combine(source, "shared");
        var wrappers = Path.Combine(source, "agents", "claude");
        if (!Directory.Exists(shared) || !Directory.Exists(wrappers))
            throw new DirectoryNotFoundException("Skills require shared/ and agents/claude/ directories.");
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
        Directory.CreateDirectory(destination);
        foreach (var skill in previous.Concat(skills).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var target = Path.Combine(destination, skill);
            if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
        }
        foreach (var (relative, file) in files)
        {
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        File.WriteAllText(Path.Combine(destination, Manifest), JsonSerializer.Serialize(skills));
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
