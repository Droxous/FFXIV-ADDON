using Questionable.Utils;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class DalamudLogTests
{
    private static readonly string Root = Path.Combine("C:", "XIVLauncher");

    [Fact]
    public void LauncherFolder_ComesFirst() =>
        Assert.Equal(Root, DalamudLog.FindFolder(Root, _ => true));

    [Fact]
    public void LogsFolder_IsTheFallback() =>
        Assert.Equal(Path.Combine(Root, "logs"),
            DalamudLog.FindFolder(Root, x => x == Path.Combine(Root, "logs", "dalamud.log")));

    [Fact]
    public void Problems_KeepTheLastOfEach()
    {
        string[] lines =
        [
            "2026-01-01 10:00:00.000 +00:00 [WRN] [TirelessDuty] first",
            "2026-01-01 10:00:01.000 +00:00 [INF] [TirelessDuty] fine",
            "2026-01-01 10:00:02.000 +00:00 [ERR] [TirelessDuty] second",
            "   at somewhere",
            "2026-01-01 10:00:03.000 +00:00 [ERR] [TirelessDuty] second",
            "2026-01-01 10:00:04.000 +00:00 [ERR] [Other] not ours",
            "2026-01-01 10:00:05.000 +00:00 [ERR] [JunkAway] third",
        ];
        Assert.Equal([lines[4], lines[6]], DalamudLog.LastProblems(lines, ["TirelessDuty", "JunkAway"], each: 1));
        Assert.Equal([lines[0], lines[4], lines[6]], DalamudLog.LastProblems(lines, ["TirelessDuty", "JunkAway"], each: 5));
    }

    [Fact]
    public void NoLog_GivesNull() => Assert.Null(DalamudLog.FindFolder(Root, _ => false));
}
