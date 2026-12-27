using ParadoxHelper.Eu5.Logs;

namespace ParadoxHelper.Eu5.Tests.Logs;

public sealed class GameLogReaderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Resets_known_year_when_log_file_is_recreated(bool pollWhileMissing)
    {
        var path = Path.Combine(Path.GetTempPath(), $"eu5-game-{Guid.NewGuid():N}.log");
        try
        {
            File.WriteAllText(path, "[20:40:51][gamestate.cpp:1005]: NEW YEAR: 1527\n");
            var reader = new GameLogReader(path);

            var first = reader.ReadNewEvents();
            Assert.Equal(1527, first[0].KnownYear);

            File.Delete(path);
            if (pollWhileMissing)
                Assert.Empty(reader.ReadNewEvents());

            File.WriteAllText(path, "[20:45:34][diplomatic_action_war.cpp:482]: WAR: Xià declared war on Wǔdìng \n");
            var second = reader.ReadNewEvents();

            Assert.Single(second);
            Assert.Null(second[0].KnownYear);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }
}
