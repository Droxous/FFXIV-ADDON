// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller;
using Questionable.Domain;
using Questionable.Tests.TestData;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class PriorityPresetsTests
{
    [Theory]
    [InlineData(3256, 0, true, true)]
    [InlineData(1563, 40001, false, true)]
    [InlineData(1556, 0, false, true)]
    [InlineData(4026, 0, true, false)]
    [InlineData(100, 0, false, false)]
    public void DutyUnlock_IsRecognized(int quest, int content, bool namesDuty, bool expected) =>
        Assert.Equal(expected, PriorityPresets.UnlocksDuty(TestQuestInfo.Create((ushort)quest)
            .With(nameof(QuestInfo.InstanceContentUnlock), (ushort)content).With(nameof(QuestInfo.NamesDuty), namesDuty)));

    [Fact]
    public void RelicQuest_UnlocksNoDuty() =>
        Assert.False(PriorityPresets.UnlocksDuty(TestQuestInfo.Create(1122)
            .With(nameof(QuestInfo.NamesDuty), true).With(nameof(QuestInfo.ClassJobs), (IReadOnlyList<Job>)[Job.DRG])));
}
