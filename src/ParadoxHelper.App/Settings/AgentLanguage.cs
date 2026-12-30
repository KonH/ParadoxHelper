namespace ParadoxHelper.App.Settings;

/// <param name="Code">Value stored in <c>settings.json</c>; null for Auto.</param>
/// <param name="EnglishName">Name passed to the agent session; null for Auto.</param>
public sealed record AgentLanguage(string? Code, string DisplayName, string? EnglishName)
{
    /// <summary>Auto and the languages EU5 ships with.</summary>
    public static IReadOnlyList<AgentLanguage> All { get; } =
    [
        new(null, "Auto", null),
        new("en", "English", "English"),
        new("fr", "Français", "French"),
        new("de", "Deutsch", "German"),
        new("es", "Español", "Spanish"),
        new("pl", "Polski", "Polish"),
        new("pt-BR", "Português (Brasil)", "Brazilian Portuguese"),
        new("ru", "Русский", "Russian"),
        new("tr", "Türkçe", "Turkish"),
        new("zh-Hans", "简体中文", "Simplified Chinese"),
        new("ja", "日本語", "Japanese"),
        new("ko", "한국어", "Korean")
    ];

    public static AgentLanguage FromCode(string? code) =>
        All.FirstOrDefault(language => language.Code == code)
        ?? throw new InvalidDataException(
            $"Unknown agentLanguage '{code}'. Use one of {string.Join(", ", All.Skip(1).Select(language => language.Code))}, or remove it for Auto.");
}
