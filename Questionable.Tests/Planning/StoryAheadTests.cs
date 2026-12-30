using Questionable.Controller.Planning;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class StoryAheadTests
{
    [Fact]
    public void Quests_ComeAfterWhatTheyNeed()
    {
        // 1 is done already, and nothing gets to 9 while 8 needs it.
        List<(ushort Id, ushort[] Needs)> quests = [(4, [3]), (3, [2]), (2, [1]), (8, [9]), (9, [8])];
        Assert.Equal([2, 3, 4], StoryAhead.Order(quests, x => new QuestId(x.Id), x => x.Needs.Select(y => new QuestId(y))).Select(x => (int)x.Id));
    }
}
