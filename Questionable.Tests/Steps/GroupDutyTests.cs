using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using NSubstitute;
using Questionable.Controller.Recovery;
using Questionable.Data;
using Questionable.External;
using Questionable.Functions;
using Questionable.Model.Common;
using Questionable.Model.Questing;
using Questionable.Tests.TestData;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class GroupDutyTests : IDisposable
{
    private const uint Territory = 1067;
    private static readonly QuestId Story = new(1190);
    private readonly ExternalOperationFixture _operations = new();
    private readonly FakeQuestGameState _state = new();
    private readonly AutoDutyProvider _autoDuty;
    private readonly GroupDuty _duty;
    private readonly Configuration _configuration = new();

    public GroupDutyTests()
    {
        var territories = (TerritoryData)RuntimeHelpers.GetUninitializedObject(typeof(TerritoryData));
        typeof(TerritoryData).GetField("_cfcs", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(territories, ImmutableDictionary<uint, TerritoryData.CfcData>.Empty
                .Add(66, new(66, "Thornmarch (Hard)", Territory, 54, 50, EContentType.Trials, 50)));
        _autoDuty = _operations.Provider<AutoDutyProvider>();
        _duty = new(territories, new QuestFunctions(new FakeQuestCatalog(), _state, new AlliedSocietyData(), new Configuration()),
            _autoDuty, new(Substitute.For<IGameGui>()), _operations.Client, _operations.Condition, _configuration);
        _state.Accepted.Add(Story.Value);
        _duty.Add(Story, _state.GetQuestSequence(Story.Value), 66);
    }

    public void Dispose() => _operations.Dispose();

    private void EnterDuty(uint territory)
    {
        _operations.Client.TerritoryType.Returns(territory);
        // Any() is an extension that reads the flags one by one.
        _operations.Condition[ConditionFlag.BoundByDuty].Returns(true);
        _operations.Condition.Any(Arg.Any<ConditionFlag[]>()).Returns(true);
    }

    [Fact]
    public void QuestGoesOn_NoLongerWaits()
    {
        Assert.Equal("Thornmarch (Hard)", _duty.Waiting);
        _duty.Add(Story, 200, 66);
        Assert.Null(_duty.Waiting);
    }

    [Fact]
    public void OwnDuty_HoldsUntilLeft()
    {
        Assert.False(_duty.Holds);
        EnterDuty(Territory);
        Assert.True(_duty.Holds);

        // The quest goes on while the player is still inside.
        _duty.Add(Story, 200, 66);
        Assert.True(_duty.Holds);
    }

    [Fact]
    public void OtherDuty_HoldsNothing()
    {
        EnterDuty(1036);
        Assert.False(_duty.Holds);
    }

    [Fact]
    public void RealPlayers_NeedConsent()
    {
        Assert.False(_configuration.Duties.QueueWithPlayers);
        Assert.False(_duty.MayQueue(66));
        _configuration.Duties.QueueWithPlayers = true;
        // Tireless Duty isn't loaded here.
        Assert.False(_duty.MayQueue(66));
    }

    [Fact]
    public void RefusedDuty_WaitsForItsOwnOnly()
    {
        _duty.Refused(66);
        Assert.True(_duty.IsRefused(66));
        Assert.False(_duty.IsRefused(67));
    }

    [Fact]
    public void AutoDutyRun_HoldsNothing()
    {
        EnterDuty(Territory);
        _autoDuty.Operation.BeginRequest(Territory);
        Assert.False(_duty.Holds);
    }
}
