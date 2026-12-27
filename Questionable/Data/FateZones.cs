// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Data;

// The sheets don't say where a FATE is, so this lists the zones by the levels of their FATEs.
internal static class FateZones
{
    internal readonly record struct Zone(uint TerritoryId, int From, int To);

    internal static IReadOnlyList<Zone> All { get; } =
    [
        new(134, 1, 14), new(141, 1, 14), new(148, 1, 14), // Middle La Noscea, Central Thanalan, Central Shroud
        new(135, 3, 20), new(140, 5, 18), new(154, 3, 15), // Lower La Noscea, Western Thanalan, North Shroud
        new(138, 10, 22), new(145, 15, 28), // Western La Noscea, Eastern Thanalan
        new(153, 20, 32), new(146, 25, 34), new(152, 28, 38), // South Shroud, Southern Thanalan, East Shroud
        new(137, 30, 38), new(139, 32, 40), // Eastern and Upper La Noscea
        new(155, 35, 49), new(180, 40, 49), new(156, 44, 50), new(147, 46, 50), // Coerthas, Outer La Noscea, Mor Dhona, Northern Thanalan
        new(397, 50, 59), new(401, 50, 59), new(398, 52, 59), new(400, 54, 59), new(399, 57, 60), new(402, 59, 60),
        new(612, 60, 69), new(613, 62, 69), new(614, 64, 69), new(622, 65, 69), new(620, 60, 70), new(621, 68, 70),
        new(813, 70, 79), new(815, 70, 79), new(816, 72, 79), new(817, 74, 79), new(814, 70, 80), new(818, 79, 80),
        new(957, 80, 89), new(956, 80, 89), new(958, 82, 89), new(959, 83, 89), new(961, 86, 90), new(960, 88, 90),
        new(1187, 90, 99), new(1188, 90, 99), new(1189, 94, 99), new(1190, 96, 99), new(1191, 98, 100), new(1192, 99, 100),
    ];

    // Zones meant for the level come first, the ones that start closest to it in front.
    internal static List<uint> For(int level) =>
    [
        .. All.Where(x => x.From <= level)
            .OrderByDescending(x => level <= x.To)
            .ThenByDescending(x => x.From)
            .Select(x => x.TerritoryId)
            .Take(6),
    ];
}
