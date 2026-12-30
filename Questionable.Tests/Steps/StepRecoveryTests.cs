using Dalamud.Plugin.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Questionable.Controller;
using Questionable.Controller.Recovery;
using Questionable.Controller.Steps;
using Questionable.Controller.Steps.Common;
using Questionable.Controller.Utils;
using Questionable.Functions;
using Questionable.Model.Questing;
using Questionable.Tests.TestData;
using Xunit;
using EAutomationType = Questionable.Controller.QuestController.EAutomationType;
using QuestProgress = Questionable.Controller.QuestController.QuestProgress;

namespace Questionable.Tests.Steps;

public sealed class StepRecoveryTests : IDisposable
{
    private readonly ExternalOperationFixture _operations = new();
    private readonly HighlightObject _highlight;
    private readonly TaskQueue _queue = new(NullLogger.Instance);
    private readonly Configuration _configuration = new();
    private readonly FakeQuestGameState _game = new() { Accepted = { 1234 }, Sequences = { [1234] = 1 } };
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed",
        Justification = "Built without its constructor, so it holds no game subscriptions to release.")]
    private readonly QuestController _controller;
    private readonly List<RunStop> _stops = [];
    private bool _goesOn = true;

    public StepRecoveryTests()
    {
        _highlight = new(_operations.Framework, _configuration, _operations.Condition, _operations.Objects);
        _operations.Client.IsLoggedIn.Returns(true);
        QuestProgressTracker tracker = new(new(new FakeQuestCatalog(), new FakeQuestGameState(), new(), _configuration), null!, _highlight, NullLogger<QuestProgressTracker>.Instance)
        {
            StartedQuest = new QuestProgress(QuestTestData.CreateQuest(new QuestId(1234),
                QuestTestData.Seq(1, new QuestStep(EInteractionType.Interact, 1, null, 132))), 1),
        };
        _controller = TestQuestController.Create(_queue, _operations, _highlight, tracker, _configuration);
        TestQuestController.Set(_controller, "_clientState", _operations.Client);
        TestQuestController.Set(_controller, "_automationType", EAutomationType.Automatic);
        TestQuestController.Set(_controller, "_questFunctions", new QuestFunctions(new FakeQuestCatalog(), _game, new(), _configuration));
        _controller.KeepsGoing = x =>
        {
            _stops.Add(x);
            return _goesOn;
        };
    }

    [Fact]
    public void QuestWentOn_RunIsBehind()
    {
        Assert.False(_controller.IsBehind);
        _game.Sequences[1234] = 2;
        Assert.True(_controller.IsBehind);
        TestQuestController.Set(_controller, "_automationType", EAutomationType.Manual);
        Assert.False(_controller.IsBehind);
    }

    [Fact]
    public void QuestHandedIn_IsNotBehind()
    {
        _game.Accepted.Clear();
        _game.Sequences[1234] = 0;
        Assert.False(_controller.IsBehind);
    }

    [Fact]
    public void CatchUp_TakesTheGamesSequence()
    {
        TestQuestController.Set(_controller, "_taskCreator", new TaskCreator(null!, null!, _operations.Client,
            Substitute.For<IChatGui>(), _configuration, NullLogger<TaskCreator>.Instance));
        _game.Sequences[1234] = 2;
        _controller.CatchUp();
        Assert.Single(_queue.RemainingTasks);
        Assert.Equal((2, 0), (_controller.StartedQuest!.Sequence, _controller.StartedQuest.Step));
        Assert.False(_controller.IsBehind);
    }

    [Fact]
    public void FailedStep_IsTriedAgain()
    {
        Assert.True(_controller.TryRetryStep(new TaskException("no route")));
        Assert.IsType<StepRetry.Task>(Assert.Single(_queue.RemainingTasks));
        Assert.Equal(EAutomationType.Automatic, _controller.AutomationType);
    }

    [Fact]
    public void FailedStep_StopsAfterMaxTries()
    {
        for (int i = 0; i < StepRetries.Max; i++)
            Assert.True(_controller.TryRetryStep(new TaskException("no route")));
        Assert.False(_controller.TryRetryStep(new TaskException("no route")));
    }

    [Fact]
    public void RecoveryOff_NeverRetries()
    {
        _configuration.Recovery.Enabled = false;
        Assert.False(_controller.TryRetryStep(new TaskException("no route")));
    }

    [Fact]
    public void PlayerNeeded_NoRetry() =>
        Assert.False(_controller.TryRetryStep(new NeedsPlayerException("missing plugin")));

    [Fact]
    public void Stop_TellsWhyAndKeepsChoices()
    {
        _controller.StopAfterCurrentQuest = true;
        StopEventArgs? seen = null;
        _controller.Stopped += (_, e) => seen = e;
        for (int i = 0; i <= StepRetries.Max; i++)
            _controller.TryRetryStep(new TaskException("no route"));
        _controller.Stop("Task failed to update");

        RunStop stop = Assert.Single(_stops);
        Assert.Equal((new QuestId(1234), (byte)1, "no route"), (stop.Quest, stop.Sequence, stop.Detail));
        Assert.False(stop.ByPlayer);
        Assert.True(seen!.GoesOn);
        Assert.True(_controller.StopAfterCurrentQuest);
    }

    [Fact]
    public void Stop_WithoutResumeClearsChoices()
    {
        _goesOn = false;
        _controller.StopAfterCurrentQuest = true;
        _controller.Stop("Task failed to update");
        Assert.False(_controller.StopAfterCurrentQuest);
    }

    [Fact]
    public void RequestedStop_IsThePlayers()
    {
        _controller.StopRequested("command");
        Assert.True(Assert.Single(_stops).ByPlayer);
    }

    [Fact]
    public void FirstCancel_IsNotThePlayers()
    {
        // A round of a plan runs like this, and an update of the navigation cancels its walk.
        TestQuestController.Set(_controller, "_automationType", EAutomationType.Manual);
        List<bool> byPlayer = [];
        _controller.Stopped += (_, e) => byPlayer.Add(e.ByPlayer);
        for (int i = 0; i < 2; i++)
        {
            _queue.Enqueue(new StepRetry.Task(TimeSpan.Zero));
            Assert.False(_controller.TryRetryStep(new MovementController.PathfindingException(
                MovementController.PathfindingFailureReason.Cancelled, "cancelled")));
            _controller.Stop("Pathfinding failed");
        }

        Assert.Equal([false, true], byPlayer);
    }

    [Fact]
    public void StopWhileWaiting_EndsWait()
    {
        bool ended = false;
        _controller.StopWaiting = () => ended = true;
        TestQuestController.Set(_controller, "_automationType", EAutomationType.Manual);
        _controller.StopRequested("command");
        Assert.True(ended);
    }

    public void Dispose()
    {
        _highlight.Dispose();
        _operations.Dispose();
    }
}
