namespace ParadoxHelper.Eu5.Install;

/// <summary>Read-only access to the installed game, kept in memory until the install changes.</summary>
public sealed class Eu5GameFiles(Eu5InstallLocator? locator = null)
{
    private readonly Eu5InstallLocator locator = locator ?? new();
    private readonly Lock gate = new();
    private (string Stamp, Eu5MapCatalog Value)? map;
    private (string Stamp, Eu5MapBorders Value)? borders;
    private (string Stamp, Eu5LevyRules Value)? levyRules;
    private (string Stamp, Eu5WarRules Value)? warRules;
    private (string Stamp, Eu5TradeRules Value)? tradeRules;
    private (string Stamp, Eu5ProductionRules Value)? productionRules;
    private (string Stamp, IReadOnlyDictionary<string, string> Value)? countryNames;
    private (string Stamp, bool Value)? build;

    public Eu5Install Locate() => locator.Locate();

    public Eu5MapCatalog GetMap(Eu5Install install)
    {
        lock (gate)
        {
            var stamp = Stamp(install.DefinitionsPath, install.DefaultMapPath, install.DefinesPath);
            if (map?.Stamp != stamp)
                map = (stamp, Eu5MapCatalog.Read(install));
            return map.Value.Value;
        }
    }

    /// <summary>Takes a few seconds on the first call: the location map is a large image.</summary>
    public Eu5MapBorders GetBorders(Eu5Install install)
    {
        lock (gate)
        {
            var stamp = Stamp(install.DefinitionsPath, install.DefaultMapPath, install.DefinesPath, install.LocationImagePath, install.LocationColorsPath, install.AdjacenciesPath);
            if (borders?.Stamp != stamp)
                borders = (stamp, Eu5MapBorders.Read(install, GetMap(install)));
            return borders.Value.Value;
        }
    }

    public Eu5LevyRules GetLevyRules(Eu5Install install)
    {
        lock (gate)
        {
            var stamp = Stamp([install.ScriptValuesPath, ..Eu5LevyRules.Files(install).Select(file => file.FullName)]);
            if (levyRules?.Stamp != stamp)
                levyRules = (stamp, Eu5LevyRules.Read(install));
            return levyRules.Value.Value;
        }
    }

    public Eu5WarRules GetWarRules(Eu5Install install)
    {
        lock (gate)
        {
            var stamp = Stamp([install.DefinesPath, ..Eu5WarRules.Files(install).Select(file => file.FullName)]);
            if (warRules?.Stamp != stamp)
                warRules = (stamp, Eu5WarRules.Read(install));
            return warRules.Value.Value;
        }
    }

    public Eu5TradeRules GetTradeRules(Eu5Install install)
    {
        lock (gate)
        {
            var stamp = Stamp([install.DefinesPath, install.ScriptValuesPath, install.GoodsNamesPath, ..Eu5TradeRules.Files(install).Select(file => file.FullName)]);
            if (tradeRules?.Stamp != stamp)
                tradeRules = (stamp, Eu5TradeRules.Read(install));
            return tradeRules.Value.Value;
        }
    }

    public Eu5ProductionRules GetProductionRules(Eu5Install install)
    {
        lock (gate)
        {
            var stamp = Stamp([..Eu5ProductionRules.Files(install).Select(file => file.FullName)]);
            if (productionRules?.Stamp != stamp)
                productionRules = (stamp, Eu5ProductionRules.Read(install));
            return productionRules.Value.Value;
        }
    }

    public IReadOnlyDictionary<string, string> GetCountryNames(Eu5Install install)
    {
        lock (gate)
        {
            var stamp = Stamp([..install.CountryNamePaths]);
            if (countryNames?.Stamp != stamp)
                countryNames = (stamp, Eu5CountryNames.Read(install));
            return countryNames.Value.Value;
        }
    }

    public bool IsBuild(Eu5Install install, string codeHash)
    {
        lock (gate)
        {
            var stamp = codeHash + Stamp(install.ExecutablePath);
            if (build?.Stamp != stamp)
                build = (stamp, install.IsBuild(codeHash));
            return build.Value.Value;
        }
    }

    private static string Stamp(params string[] paths) => string.Join('|', paths.Select(path =>
    {
        var file = new FileInfo(path);
        return file.Exists ? $"{path}:{file.Length}:{file.LastWriteTimeUtc.Ticks}" : path;
    }));
}
