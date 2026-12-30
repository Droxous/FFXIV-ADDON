namespace Questionable.Controller;

internal enum EErrorKind
{
    Path,
    MappingTheRealm,
    Death,
    Step,
    Other,
    Artisan,
    AutoDuty,
    Feesh,
    GatherChill,
    Knightshopper,
}

internal static class ErrorKinds
{
    // A message starting with a plugin's name counts as that plugin's failure.
    private static readonly (string Prefix, EErrorKind Kind)[] Plugins =
    [
        (Brand.Navigation, EErrorKind.MappingTheRealm),
        ("Artisan", EErrorKind.Artisan),
        ("AutoDuty", EErrorKind.AutoDuty),
        (Brand.Duty, EErrorKind.AutoDuty),
        ("Feesh", EErrorKind.Feesh),
        ("Gather & Chill", EErrorKind.GatherChill),
        ("Knightshopper", EErrorKind.Knightshopper),
        (Brand.Shop, EErrorKind.Knightshopper),
    ];

    internal static EErrorKind FromMessage(string message) =>
        Plugins.FirstOrDefault(x => message.StartsWith(x.Prefix, StringComparison.Ordinal)) is { Prefix: not null } plugin
            ? plugin.Kind
            : EErrorKind.Step;
}
