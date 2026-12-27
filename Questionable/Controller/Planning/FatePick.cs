// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Planning;

internal static class FatePick
{
    // A mount covers about this much a second.
    private const float Speed = 10;
    private const int MinSeconds = 90;
    private const int MinSecondsToCollect = 240;
    internal const int LevelsAbove = 3;

    internal sealed record Option(ushort Id, string Name, int Level, int Progress, long SecondsLeft, bool Bonus, float Distance,
        bool Collects, bool Crafts = false);

    internal static Option? Best(IEnumerable<Option> options, int playerLevel, Func<ushort, bool> avoid) =>
        options.Where(x => !avoid(x.Id) && !x.Crafts && x.Level <= playerLevel + LevelsAbove && CanMakeIt(x))
            .MinBy(Cost);

    // Others may finish it before the character gets there. Fetching ten items takes longer than a few kills.
    internal static bool CanMakeIt(Option option) =>
        option.SecondsLeft >= (option.Collects ? MinSecondsToCollect : MinSeconds) + option.Distance / Speed &&
        option.Progress < (option.Collects ? 60 : option.Distance > 100 ? 70 : 90);

    // Seconds until it's likely done. A bonus is worth a detour.
    private static float Cost(Option option) =>
        option.Distance / Speed + (100 - option.Progress) * (option.Collects ? 1.2f : 0.6f) - (option.Bonus ? 90 : 0);
}
