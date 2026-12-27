// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Microsoft.Extensions.Logging.Abstractions;
using Questionable.Controller.Recovery;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class FightMemoryTests
{
    private static readonly DateTime Now = new(2026, 1, 1);
    private static readonly QuestId Quest = new(939);

    private static FightMemory Create(string? file = null) => new(file: file, NullLogger<FightMemory>.Instance);

    [Fact]
    public void DeathInLostFight_CountsOnce()
    {
        FightMemory memory = Create();
        memory.Enter(Quest, 2);
        Assert.Equal(1, memory.Died(["Ixal (40)"], Now)!.Lost);
        Assert.Null(memory.Died([], Now));
        Assert.Equal(1, memory.Lose("Haurchefant", [7], Now)!.Lost);

        memory.Enter(Quest, 2);
        Assert.Equal(2, memory.Lose("Haurchefant", [7], Now)!.Lost);
        Assert.Equal([7u], memory.Lesson.Killers);
        Assert.Equal(0, memory.Of(Quest, 3).Lost);
    }

    [Fact]
    public void OtherFights_TeachNothing()
    {
        FightMemory memory = Create();
        Assert.Null(memory.Died([], Now));
        memory.Enter(Quest, 2);
        memory.Enter(null, -1);
        Assert.Null(memory.Lose(null, [], Now));
        Assert.Empty(memory.Fights);
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    [InlineData(255, 1)]
    [InlineData(null, 0)]
    public void NextSequence_MeansWon(int? sequence, int won)
    {
        FightMemory memory = Create();
        memory.Enter(Quest, 2);
        memory.Observe(_ => (byte?)sequence, Now);
        memory.Observe(_ => (byte?)sequence, Now);
        Assert.Equal(won, memory.Of(Quest, 2).Won);
    }

    [Fact]
    public void Lessons_AreKept()
    {
        string file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
        try
        {
            FightMemory memory = Create(file);
            memory.Enter(Quest, 2);
            memory.Lose("Haurchefant", [7, 8], Now);
            FightLesson read = Create(file).Of(Quest, 2);
            Assert.Equal(("Haurchefant", 1), (read.Fallen, read.AllyLosses));
            Assert.Equal([7u, 8u], read.Killers);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void EachLoss_ChangesSomething()
    {
        Assert.Null(new FightLesson().Change);
        Assert.Null(new FightLesson(Unclear: 1).Change);
        Assert.NotEqual(new FightLesson(AllyLosses: 1).Change, new FightLesson(AllyLosses: 2).Change);
        Assert.True(new FightLesson(AllyLosses: 3).HelpsAbove < new FightLesson(AllyLosses: 2).HelpsAbove);
        // Being defeated as well means that helping while hurt was too much.
        Assert.Equal(0.4f, new FightLesson(AllyLosses: 2, Deaths: 1).HelpsAbove);
    }
}
