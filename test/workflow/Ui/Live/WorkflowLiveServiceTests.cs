// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// Covers <see cref="WorkflowLiveService"/> with a clock the test moves and an events stream the test writes: the chosen
/// interval, the stream and what happens when it fails, the pause while the tab is hidden, one stream per tab, and the
/// end of a sign-in.
/// </summary>
/// <remarks>
/// The service works on threads of its own, so a test waits for what it expects to happen and never for a time to pass; that
/// something must not happen is shown by the clock not having reached what would make it happen.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
	Justification = "Every service is disposed with await using, and what the scripted streams hand out is disposed by the reader.")]
public sealed partial class WorkflowLiveServiceTests : WorkflowUiTestContext
{
	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(15);

	private const string PREFERENCE = "workflow.live-choice";

	private readonly ManualClock _clock = new(new DateTimeOffset(2026, 1, 2, 10, 0, 0, TimeSpan.Zero));
	private readonly FakeUiPreferenceStore _preferences = new();

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(5)]
	[InlineData(10)]
	[InlineData(30)]
	public async Task AChosenInterval_ReadsOncePerInterval_AndNeverEarly(int seconds)
	{
		await using WorkflowLiveService service = Create();
		TimeSpan interval = TimeSpan.FromSeconds(seconds);
		await service.SetChoiceAsync(WorkflowLiveChoice.Every(interval), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);

		for (int round = 1; round <= 3; round++)
		{
			await ArmedAsync(interval).ConfigureAwait(true);

			_clock.Advance(interval - TimeSpan.FromMilliseconds(1));
			Assert.Equal(round - 1, reads.Count);

			_clock.Advance(TimeSpan.FromMilliseconds(1));
			await UntilAsync(() => reads.Count == round, $"read number {round}").ConfigureAwait(true);
			Assert.Equal(WorkflowLiveRefreshReason.Poll, reads.Reasons[^1]);
		}

		Assert.Equal(WorkflowLiveMode.Polling, service.State.Mode);
		Assert.Equal(interval, service.State.PollingInterval);
	}

	[Fact]
	public async Task ASlowRead_DelaysTheNextOneInsteadOfOverlappingIt()
	{
		await using WorkflowLiveService service = Create();
		await service.SetChoiceAsync(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(2)), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Reads reads = new() { Gate = release.Task };
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		await ArmedAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);

		_clock.Advance(TimeSpan.FromSeconds(2));
		await UntilAsync(() => reads.Count == 1, "the first read to start").ConfigureAwait(true);

		// The read is still under way: the clock may run on, and no timer is waiting that could start another.
		_clock.Advance(TimeSpan.FromMinutes(1));
		Assert.Equal(1, reads.Count);
		Assert.Empty(_clock.DueTimes);

		release.SetResult();
		await ArmedAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
		Assert.Equal(1, reads.Count);
	}

	[Fact]
	public async Task WithoutTheFeature_LiveIsReadOnATimerAtTheDefaultInterval_AndTheStreamIsNotOffered()
	{
		await using WorkflowLiveService service = Create();
		await service.InitializeAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);

		// The server's default is two seconds; the browser's is five, which the browser suite covers.
		await ArmedAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromSeconds(2));
		await UntilAsync(() => reads.Count == 1, "the first read").ConfigureAwait(true);

		Assert.Equal(WorkflowLiveMode.Polling, service.State.Mode);
		Assert.Equal(TimeSpan.FromSeconds(2), service.State.PollingInterval);
		Assert.False(service.State.PushAvailable);
		Assert.True(service.State.Choice.IsLive);
		Assert.Equal(0, ApiClient.EventStreamsOpened);
	}

	[Fact]
	public async Task OffReadsNothing_AndLeavingItReadsOnceAtOnce()
	{
		await using WorkflowLiveService service = Create();
		await service.SetChoiceAsync(WorkflowLiveChoice.Off, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Off && service.PlansStarted == 1, "the session to wait for the user").ConfigureAwait(true);

		_clock.Advance(TimeSpan.FromMinutes(10));
		Assert.Equal(0, reads.Count);
		Assert.Empty(_clock.DueTimes);

		await service.SetChoiceAsync(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(5)), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		// What was missed while nothing was read is read as soon as reading is on again.
		await UntilAsync(() => reads.Count == 1, "the read on leaving Off").ConfigureAwait(true);
		Assert.Equal(WorkflowLiveRefreshReason.Resync, reads.Reasons[0]);
		await ArmedAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(true);
	}

	[Fact]
	public async Task ASubscriberThatPollsWhenOff_IsReadAtTheDefaultInterval_AndTheOthersAreNot()
	{
		await using WorkflowLiveService service = Create();
		await service.SetChoiceAsync(WorkflowLiveChoice.Off, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Reads quiet = new();
		using IDisposable first = service.Subscribe("default", "i-1", quiet.HandleAsync);
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Off && service.PlansStarted == 1, "the session to wait for the user").ConfigureAwait(true);

		Reads awaiting = new();
		using IDisposable second = service.Subscribe("default", "i-1", awaiting.HandleAsync, new WorkflowLiveSubscriptionOptions { PollsWhenOff = true });

		// Reading starts with a resync, since nothing was read while the session waited, and goes on at the default interval.
		await UntilAsync(() => awaiting.Count == 1, "the first read").ConfigureAwait(true);
		await ArmedAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromSeconds(2));

		await UntilAsync(() => awaiting.Count == 2, "the awaited read").ConfigureAwait(true);
		Assert.Equal(WorkflowLiveMode.Polling, service.State.Mode);

		// What the user switched off stays off for the other subscriber.
		Assert.Equal(0, quiet.Count);
	}

	[Fact]
	public async Task LiveWithTheFeature_ReadsOnTheFirstItemAndOnEveryChange()
	{
		ScriptedEventStream stream = new();
		ApiClient.EventsResponse = stream.Response;
		await using WorkflowLiveService service = Create(push: true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the stream to open").ConfigureAwait(true);

		// Until the stream says anything, nothing is read and the state says so.
		Assert.Equal(0, reads.Count);
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Connecting, "Connecting").ConfigureAwait(true);

		await stream.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => reads.Count == 1, "the read on the first item").ConfigureAwait(true);
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Live, "Live").ConfigureAwait(true);

		await stream.SendAsync(ScriptedEventStream.Change()).ConfigureAwait(true);
		await UntilAsync(() => reads.Count == 2, "the read on a change").ConfigureAwait(true);

		Assert.Equal([WorkflowLiveRefreshReason.Resync, WorkflowLiveRefreshReason.Change], reads.Reasons);
		Assert.True(service.State.PushAvailable);
		Assert.Null(service.State.PollingInterval);
		Assert.Equal(1, ApiClient.EventStreamsOpened);
	}

	[Fact]
	public async Task ChangesThatComeWhileAReadRuns_AreMergedIntoOneMoreRead()
	{
		ScriptedEventStream stream = new();
		ApiClient.EventsResponse = stream.Response;
		await using WorkflowLiveService service = Create(push: true);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Reads reads = new() { Gate = release.Task };
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the stream to open").ConfigureAwait(true);
		await stream.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => reads.Count == 1, "the first read to start").ConfigureAwait(true);

		await stream.SendAsync(ScriptedEventStream.Change(), ScriptedEventStream.Change(), ScriptedEventStream.Change()).ConfigureAwait(true);
		await UntilAsync(() => service.StreamItems == 4, "the service to have taken the changes").ConfigureAwait(true);
		release.SetResult();

		await UntilAsync(() => reads.Count == 2, "the merged read").ConfigureAwait(true);
		await Task.Delay(50, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal([WorkflowLiveRefreshReason.Resync, WorkflowLiveRefreshReason.Change], reads.Reasons);
	}

	[Fact]
	public async Task ASubscriberThatIsFinished_EndsItsSubscription_AndTheStreamStopsWithTheLastOne()
	{
		ScriptedEventStream stream = new();
		ApiClient.EventsResponse = stream.Response;
		await using WorkflowLiveService service = Create(push: true);
		Reads reads = new() { Answer = static () => WorkflowLiveFollow.Finished };
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the stream to open").ConfigureAwait(true);

		await stream.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);

		await stream.Closed.WaitAsync(_wait, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Idle, "nothing to be followed").ConfigureAwait(true);
		Assert.Equal(1, reads.Count);
	}

	[Fact]
	public async Task AFinishedInstance_StopsThePollingTimerToo()
	{
		await using WorkflowLiveService service = Create();
		await service.SetChoiceAsync(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(1)), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Reads reads = new() { Answer = static () => WorkflowLiveFollow.Finished };
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		await ArmedAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(true);

		_clock.Advance(TimeSpan.FromSeconds(1));

		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Idle, "nothing to be followed").ConfigureAwait(true);
		await UntilAsync(() => _clock.DueTimes.Count == 0, "the timer to stop").ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromMinutes(1));
		Assert.Equal(1, reads.Count);
	}

	[Fact]
	public async Task ASubscriberThatTheStreamTellsNothingAbout_IsAlsoReadEveryThreeSecondsWhileTheStreamIsOpen()
	{
		ScriptedEventStream stream = new();
		ApiClient.EventsResponse = stream.Response;
		await using WorkflowLiveService service = Create(push: true);
		Reads page = new();
		Reads log = new();
		using IDisposable one = service.Subscribe("default", "i-1", page.HandleAsync);
		using IDisposable two = service.Subscribe("default", "i-1", log.HandleAsync, new WorkflowLiveSubscriptionOptions { TimedWhileLive = true });
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the stream to open").ConfigureAwait(true);
		await stream.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => page.Count == 1 && log.Count == 1, "both to be read").ConfigureAwait(true);
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Live, "Live").ConfigureAwait(true);

		for (int round = 2; round <= 3; round++)
		{
			await ArmedAsync(WorkflowLiveService.TimedInterval).ConfigureAwait(true);
			_clock.Advance(WorkflowLiveService.TimedInterval);
			await UntilAsync(() => log.Count == round, $"read number {round} of the log").ConfigureAwait(true);
		}

		// The page is told by the stream alone.
		Assert.Equal(1, page.Count);
		Assert.Equal(WorkflowLiveMode.Live, service.State.Mode);
	}

	[Fact]
	public async Task ASubscriptionAfterDisposal_FollowsNothing()
	{
		WorkflowLiveService service = Create();
		await service.DisposeAsync().ConfigureAwait(true);
		Reads reads = new();

		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		_clock.Advance(TimeSpan.FromMinutes(1));

		Assert.Equal(0, reads.Count);
		Assert.Equal(0, ApiClient.EventStreamsOpened);
	}

	[Fact]
	public async Task Disposal_ClosesTheStreamAndStopsEveryTimer()
	{
		ScriptedEventStream stream = new();
		ApiClient.EventsResponse = stream.Response;
		WorkflowLiveService service = Create(push: true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the stream to open").ConfigureAwait(true);
		await stream.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => reads.Count == 1, "the first read").ConfigureAwait(true);

		await service.DisposeAsync().ConfigureAwait(true);

		await stream.Closed.WaitAsync(_wait, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		await UntilAsync(() => _clock.DueTimes.Count == 0, "the timers to stop").ConfigureAwait(true);
	}

	[Fact]
	public async Task StateChanges_AreReportedOnce_EachTimeTheyHappen()
	{
		await using WorkflowLiveService service = Create();
		int reported = 0;
		service.StateChanged += (_, _) => Interlocked.Increment(ref reported);

		await service.SetChoiceAsync(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(5)), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		int afterChoice = Volatile.Read(ref reported);
		await service.SetChoiceAsync(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(5)), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(afterChoice >= 1);
		Assert.Equal(afterChoice, Volatile.Read(ref reported));
	}

	/// <summary>The script runtime of a page that is only rendered ahead, which refuses every call.</summary>
	private sealed class NoBrowser : IJSRuntime
	{
		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
			=> throw new InvalidOperationException("There is no browser during a render ahead.");

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
			=> throw new InvalidOperationException("There is no browser during a render ahead.");
	}

	private UiSessionState SessionState => Services.GetRequiredService<UiSessionState>();

	private WorkflowLiveService Create(bool push = false, IUiPreferenceStore? preferences = null, IJSRuntime? runtime = null)
	{
		if (push)
		{
			OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_EVENTS]);
		}

		return new WorkflowLiveService(
			ApiClient,
			Services.GetRequiredService<WorkflowPermissionProvider>(),
			Services.GetRequiredService<WorkflowHubSelection>(),
			runtime ?? JSInterop.JSRuntime,
			preferences ?? _preferences,
			_clock,
			SessionState,
			Services.GetRequiredService<AuthenticationStateProvider>());
	}

	// The timer that the service has to arm before the clock can be moved to fire it.
	private Task ArmedAsync(TimeSpan due)
		=> UntilAsync(() => _clock.DueTimes.Contains(_clock.GetUtcNow() + due), $"a timer due in {due}");

	private static async Task UntilAsync(Func<bool> condition, string what)
	{
		Stopwatch watch = Stopwatch.StartNew();

		while (!condition())
		{
			if (watch.Elapsed > _wait)
			{
				Assert.Fail($"Timed out waiting for {what}.");
			}

			await Task.Delay(5, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
	}

	/// <summary>What a subscriber was asked, and a way to hold it up.</summary>
	private sealed class Reads
	{
		private readonly ConcurrentQueue<WorkflowLiveRefreshReason> _reasons = new();

		public int Count => _reasons.Count;

		public WorkflowLiveRefreshReason[] Reasons => [.. _reasons];

		public Task? Gate { get; init; }

		public Func<WorkflowLiveFollow> Answer { get; init; } = static () => WorkflowLiveFollow.Continue;

		public async Task<WorkflowLiveFollow> HandleAsync(WorkflowLiveRefreshReason reason, CancellationToken cancellationToken)
		{
			_reasons.Enqueue(reason);

			if (Gate is { } gate)
			{
				await gate.ConfigureAwait(false);
			}

			return Answer();
		}
	}
}
