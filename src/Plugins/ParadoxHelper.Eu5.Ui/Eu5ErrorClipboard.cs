using Avalonia.Input.Platform;

namespace ParadoxHelper.Eu5.Ui;

public static class Eu5ErrorClipboard
{
    public const string CopiedMessage = "Copied error to clipboard.";
    public const string UnavailableMessage = "Could not copy the error: clipboard is unavailable.";

    public static async Task<string> CopyAsync(IClipboard? clipboard, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "There is no error text to copy.";
        }

        if (clipboard is null)
        {
            return UnavailableMessage;
        }

        try
        {
            await clipboard.SetTextAsync(text);
            return CopiedMessage;
        }
        catch (Exception exception)
        {
            return $"Could not copy the error: {exception.Message}";
        }
    }
}
