namespace ParadoxHelper.Core;

public static class SaveAgeFormatter
{
    public static string FormatAgo(TimeSpan age)
    {
        var compact = FormatCompact(age);
        return compact == "just now" ? compact : compact + " ago";
    }

    public static string FormatCompact(TimeSpan age)
    {
        if (age < TimeSpan.Zero) age = TimeSpan.Zero;
        if (age.TotalMinutes < 1) return "just now";
        if (age.TotalHours < 1) return $"{(int)age.TotalMinutes} min";
        if (age.TotalHours < 24) return $"{(int)age.TotalHours} h";
        return $"{(int)age.TotalDays} d";
    }
}
