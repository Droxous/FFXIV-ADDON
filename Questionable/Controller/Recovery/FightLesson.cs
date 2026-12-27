// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Text.Json.Serialization;

namespace Questionable.Controller.Recovery;

// How often a fight of a quest was won and lost, and what that means for the next try. Each loss changes something.
internal sealed record FightLesson(int Won = 0, int Deaths = 0, int AllyLosses = 0, int Unclear = 0, DateTime At = default)
{
    private const float OwnLow = 0.4f;
    private const float Tired = 0.75f;
    private const float Near = 30;

    // Who was defeated last, and by what.
    public string? Fallen { get; init; }
    public IReadOnlyList<uint> Killers { get; init; } = [];
    public IReadOnlyList<string> Enemies { get; init; } = [];

    [JsonIgnore]
    public int Lost => Deaths + AllyLosses + Unclear;

    [JsonIgnore]
    public bool IsCareful => Lost > 0;

    // Added to the health at which healing starts.
    [JsonIgnore]
    public float HealsEarlier => Math.Min(Deaths * 0.15f, 0.3f);

    [JsonIgnore]
    public float RestsBelow => Deaths > 0 ? 0.9f : Tired;

    // The first time others are helped at any health. If that isn't enough, also while the player is hurt.
    [JsonIgnore]
    public float HelpsAbove => Math.Clamp(OwnLow - 0.1f * (AllyLosses - 1 - Deaths), 0.2f, OwnLow);

    [JsonIgnore]
    public float HelpsWithin => Near + 10 * Math.Clamp(AllyLosses - 1, 0, 2);

    // Null: the same as before.
    [JsonIgnore]
    public string? Change
    {
        get
        {
            List<string> parts = [];
            if (Deaths > 0)
                parts.Add(_L("heals earlier and rests before the fight"));
            if (AllyLosses > 0)
                parts.Add(AllyLosses > 1 ? _L("helps the others even when hurt, and from further away") : _L("helps the others first"));
            return parts.Count == 0 ? null : _LF("The next try {0}.", string.Join(", ", parts));
        }
    }
}
