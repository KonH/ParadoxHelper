using ParadoxHelper.Eu5.Clausewitz;

namespace ParadoxHelper.Eu5.Install;

internal static class Eu5ScriptFile
{
    /// <exception cref="Eu5InstallException">The file is missing or is not valid script.</exception>
    public static List<ClausewitzPair> Read(string path)
    {
        try
        {
            using var reader = new ClausewitzReader(File.OpenText(path)) { AllowComparisons = true };
            var pairs = new List<ClausewitzPair>();
            while (reader.PeekToken().Kind != ClausewitzTokenKind.End)
            {
                var key = reader.ReadToken();
                if (!key.IsScalar || !reader.ReadToken().IsOperator)
                    throw new ClausewitzParseException("Expected 'key ='", key.Line, key.Column);
                pairs.Add(new(key.Text, reader.ReadValue()));
            }

            return pairs;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ClausewitzParseException)
        {
            throw new Eu5InstallException($"Cannot read the EU5 game file '{path}': {exception.Message}", exception);
        }
    }
}
