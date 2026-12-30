using Questionable.Controller.Steps.Shared;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class ErrandsTests
{
    private static QuestStep Buy(uint item, int? count = null) => new() { InteractionType = EInteractionType.PurchaseItem, ItemId = item, ItemCount = count };

    [Fact]
    public void Needs_AreWhatIsLeftToBuy()
    {
        QuestSequence[] sequences =
        [
            new() { Sequence = 1, Steps = [Buy(1, 3)] },
            new() { Sequence = 2, Steps = [Buy(4868), new() { InteractionType = EInteractionType.UseItem, ItemId = 4868 }] },
            new() { Sequence = 255, Steps = [Buy(4868, 2), Buy(7, 5)] },
        ];
        Assert.Equal([new(4868, 3), new(7, 5)], Errands.NeedsOf(sequences, 2));
    }

    [Fact]
    public void SpecialPurchases_AreLeftToTheQuest()
    {
        QuestStep conditional = Buy(1), highQuality = Buy(2);
        conditional.SkipConditions = new();
        highQuality.ItemQuality = EItemQuality.HQ;
        Assert.Empty(Errands.NeedsOf([new() { Sequence = 0, Steps = [conditional, highQuality] }], 0));
    }
}
