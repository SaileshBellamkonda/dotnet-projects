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

public sealed partial class WorkflowLiveServiceTests
{
	[Fact]
	public async Task AStreamThatFails_FallsBackToPollingAndGoesLiveAgainWhenItOpens()
	{
		ScriptedEventStream first = new();
		ScriptedEventStream second = new();
		Queue<ScriptedEventStream> streams = new([first, second]);
		ApiClient.EventsResponse = () => streams.Dequeue().Response();
		await using WorkflowLiveService service = Create(push: true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the stream to open").ConfigureAwait(true);
		await first.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Live, "Live").ConfigureAwait(true);

		first.Break();

		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Reconnecting, "Reconnecting").ConfigureAwait(true);
		Assert.Equal(TimeSpan.FromSeconds(2), service.State.PollingInterval);

		// Meanwhile the screen is read on a timer.
		await ArmedAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromSeconds(1));

		// The stream is tried again after the first pause of a second, and answers.
		await UntilAsync(() => ApiClient.EventStreamsOpened == 2, "the stream to be opened again").ConfigureAwait(true);
		await second.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Live, "Live again").ConfigureAwait(true);
		await UntilAsync(() => reads.Count == 2, "the read after the stream is back").ConfigureAwait(true);
		Assert.Equal(WorkflowLiveRefreshReason.Resync, reads.Reasons[^1]);
		Assert.Null(service.State.PollingInterval);
	}

	[Fact]
	public async Task AStreamThatKeepsFailing_IsTriedAgainWithAPauseThatDoublesToThirtySeconds()
	{
		ApiClient.EventsResponse = static () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
		await using WorkflowLiveService service = Create(push: true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the first attempt").ConfigureAwait(true);

		// Attempts come after 1, 2, 4, 8, 16, 30 and 30 seconds.
		int opened = 1;
		int polled = 0;
		foreach (int pause in new[] { 1, 2, 4, 8, 16, 30, 30 })
		{
			await ArmedAsync(TimeSpan.FromSeconds(pause)).ConfigureAwait(true);

			if (pause > 1)
			{
				// One second short of the pause: no attempt yet, whatever else fires on the way.
				_clock.Advance(TimeSpan.FromSeconds(pause - 1));
				Assert.Equal(opened, ApiClient.EventStreamsOpened);

				// A pause longer than the interval of two seconds has the screen read once on the way, which is waited for.
				if (pause > 2)
				{
					polled++;
					int expected = polled;
					await UntilAsync(() => reads.Count >= expected, $"read number {expected} on a timer while the stream was down").ConfigureAwait(true);
				}

				await ArmedAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(true);
				_clock.Advance(TimeSpan.FromSeconds(1));
			}
			else
			{
				_clock.Advance(TimeSpan.FromSeconds(1));
			}

			opened++;
			await UntilAsync(() => ApiClient.EventStreamsOpened == opened, $"attempt number {opened}").ConfigureAwait(true);
			await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Reconnecting, "Reconnecting").ConfigureAwait(true);
		}

		// Polling went on meanwhile, and only polling: the stream never answered.
		Assert.All(reads.Reasons, static reason => Assert.Equal(WorkflowLiveRefreshReason.Poll, reason));
	}

	[Fact]
	public async Task AStreamThatAnswersAfterFailing_StartsItsPausesAgainFromOneSecond()
	{
		ScriptedEventStream first = new();
		ScriptedEventStream second = new();
		int attempt = 0;
		ApiClient.EventsResponse = () => ++attempt switch
		{
			1 => new HttpResponseMessage(HttpStatusCode.BadGateway),
			2 => first.Response(),
			3 => new HttpResponseMessage(HttpStatusCode.BadGateway),
			_ => second.Response(),
		};
		await using WorkflowLiveService service = Create(push: true);
		using IDisposable subscription = service.Subscribe("default", "i-1", new Reads().HandleAsync);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the first attempt").ConfigureAwait(true);

		await ArmedAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromSeconds(1));
		await UntilAsync(() => ApiClient.EventStreamsOpened == 2, "the second attempt").ConfigureAwait(true);
		await first.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Live, "Live").ConfigureAwait(true);

		first.End();
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Reconnecting, "Reconnecting after the end of the stream").ConfigureAwait(true);

		// The pause was a second again, not four: the failure before the answer is forgotten.
		await ArmedAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromSeconds(1));
		await UntilAsync(() => ApiClient.EventStreamsOpened == 3, "the third attempt").ConfigureAwait(true);
	}

	[Fact]
	public async Task AStreamThatNeverAnswers_CountsAsFailedAndIsReadOnATimerMeanwhile()
	{
		ScriptedEventStream silent = new();
		ApiClient.EventsResponse = silent.Response;
		await using WorkflowLiveService service = Create(push: true);
		using IDisposable subscription = service.Subscribe("default", "i-1", new Reads().HandleAsync);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the stream to open").ConfigureAwait(true);
		await ArmedAsync(WorkflowLiveService.ConnectTimeout).ConfigureAwait(true);

		_clock.Advance(WorkflowLiveService.ConnectTimeout);

		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Reconnecting, "Reconnecting").ConfigureAwait(true);
		await silent.Closed.WaitAsync(_wait, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	[Fact]
	public async Task AStreamTheApiDoesNotHave_IsNotTriedAgain_AndLiveIsNoLongerOffered()
	{
		ApiClient.EventsResponse = static () => new HttpResponseMessage(HttpStatusCode.NotImplemented);
		await using WorkflowLiveService service = Create(push: true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);

		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the stream to be tried").ConfigureAwait(true);
		await UntilAsync(() => service.State is { Mode: WorkflowLiveMode.Polling, PushAvailable: false }, "polling without the stream").ConfigureAwait(true);
		await ArmedAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromMinutes(2));

		Assert.Equal(1, ApiClient.EventStreamsOpened);
	}

	[Fact]
	public async Task AStreamTheUserMayNotOpen_IsNotTriedAgain()
	{
		ApiClient.EventsResponse = static () => new HttpResponseMessage(HttpStatusCode.Forbidden);
		await using WorkflowLiveService service = Create(push: true);
		using IDisposable subscription = service.Subscribe("default", "i-1", new Reads().HandleAsync);

		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the stream to be tried").ConfigureAwait(true);
		await UntilAsync(() => service.State is { Mode: WorkflowLiveMode.Polling, PushAvailable: false }, "polling without the stream").ConfigureAwait(true);
		await ArmedAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromMinutes(2));

		Assert.Equal(1, ApiClient.EventStreamsOpened);
	}

	[Fact]
	public async Task AnInstanceThatIsGone_IsNotFollowedAnyMore()
	{
		ApiClient.EventsResponse = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
		await using WorkflowLiveService service = Create(push: true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);

		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Idle && ApiClient.EventStreamsOpened == 1, "the end of following").ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromMinutes(2));

		Assert.Equal(1, ApiClient.EventStreamsOpened);
		Assert.Equal(0, reads.Count);
	}

	[Fact]
	public async Task A401OnTheStream_StopsEverythingAndSaysThatTheUserHasToSignInAgain()
	{
		ApiClient.EventsResponse = static () => new HttpResponseMessage(HttpStatusCode.Unauthorized);
		await using WorkflowLiveService service = Create(push: true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);

		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.SignInRequired, "the sign-in state").ConfigureAwait(true);
		await UntilAsync(() => _clock.DueTimes.Count == 0, "the timers to stop").ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromMinutes(5));

		// The layout of the screens learns it from the same place as for any other refused call.
		Assert.True(SessionState.SignInRequired);
		Assert.Equal(1, ApiClient.EventStreamsOpened);
		Assert.Equal(0, reads.Count);
		Assert.Empty(_clock.DueTimes);
	}

	[Fact]
	public async Task ASignInThatAPollingReadFoundToBeOver_StopsTheTimer()
	{
		await using WorkflowLiveService service = Create();
		await service.SetChoiceAsync(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(2)), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		await ArmedAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true);

		// A refused read is reported by the client of the screen, whose own scope this is.
		SessionState.ReportSignInRequired();

		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.SignInRequired, "the sign-in state").ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromMinutes(1));
		Assert.Equal(0, reads.Count);
		Assert.Empty(_clock.DueTimes);
	}

	[Fact]
	public async Task AUserWhoTurnedAnonymous_StopsTheStream()
	{
		ScriptedEventStream stream = new();
		ApiClient.EventsResponse = stream.Response;
		await using WorkflowLiveService service = Create(push: true);
		using IDisposable subscription = service.Subscribe("default", "i-1", new Reads().HandleAsync);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the stream to open").ConfigureAwait(true);
		await stream.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Live, "Live").ConfigureAwait(true);

		// The sign-in of the circuit ended: a stream that was opened with it must not go on.
		Authorization.SetNotAuthorized();

		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.SignInRequired, "the sign-in state").ConfigureAwait(true);
		await stream.Closed.WaitAsync(_wait, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	[Fact]
	public async Task AHiddenTab_StopsTheTimer_AndReadsOnceWhenShown()
	{
		await using WorkflowLiveService service = Create();
		await service.SetChoiceAsync(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(5)), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		await ArmedAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(true);

		await service.SetVisibilityAsync(false).ConfigureAwait(true);

		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Paused, "Paused").ConfigureAwait(true);
		await UntilAsync(() => _clock.DueTimes.Count == 0, "the timer to stop").ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromMinutes(10));
		Assert.Equal(0, reads.Count);

		await service.SetVisibilityAsync(true).ConfigureAwait(true);

		await UntilAsync(() => reads.Count == 1, "the read on return").ConfigureAwait(true);
		Assert.Equal(WorkflowLiveRefreshReason.Resync, reads.Reasons[0]);
		await ArmedAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(true);
		Assert.Equal(WorkflowLiveMode.Polling, service.State.Mode);
	}

	[Fact]
	public async Task AHiddenTab_ClosesTheStream_AndReadsOnceWhenItIsShown()
	{
		ScriptedEventStream first = new();
		ScriptedEventStream second = new();
		Queue<ScriptedEventStream> streams = new([first, second]);
		ApiClient.EventsResponse = () => streams.Dequeue().Response();
		await using WorkflowLiveService service = Create(push: true);
		Reads reads = new();
		using IDisposable subscription = service.Subscribe("default", "i-1", reads.HandleAsync);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the stream to open").ConfigureAwait(true);
		await first.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => reads.Count == 1, "the first read").ConfigureAwait(true);

		await service.SetVisibilityAsync(false).ConfigureAwait(true);

		await first.Closed.WaitAsync(_wait, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Paused, "Paused").ConfigureAwait(true);
		await UntilAsync(() => _clock.DueTimes.Count == 0, "the timers to stop").ConfigureAwait(true);
		_clock.Advance(TimeSpan.FromMinutes(10));
		Assert.Equal(1, ApiClient.EventStreamsOpened);

		await service.SetVisibilityAsync(true).ConfigureAwait(true);

		// The stream's first item is the one resync: the tab is read once, not twice.
		await UntilAsync(() => ApiClient.EventStreamsOpened == 2, "the stream to open again").ConfigureAwait(true);
		await second.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => reads.Count == 2, "the read on return").ConfigureAwait(true);
		await Task.Delay(50, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal([WorkflowLiveRefreshReason.Resync, WorkflowLiveRefreshReason.Resync], reads.Reasons);
	}

	[Fact]
	public async Task OneStreamPerTab_ASecondSubscriberToTheSameInstanceSharesIt()
	{
		ScriptedEventStream stream = new();
		ApiClient.EventsResponse = stream.Response;
		await using WorkflowLiveService service = Create(push: true);
		Reads first = new();
		Reads second = new();
		IDisposable one = service.Subscribe("default", "i-1", first.HandleAsync);
		using IDisposable two = service.Subscribe("default", "i-1", second.HandleAsync);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the stream to open").ConfigureAwait(true);

		await stream.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => first.Count == 1 && second.Count == 1, "both to be told").ConfigureAwait(true);
		Assert.Equal(1, ApiClient.EventStreamsOpened);

		// One subscriber letting go leaves the stream to the other.
		one.Dispose();
		await stream.SendAsync(ScriptedEventStream.Change()).ConfigureAwait(true);
		await UntilAsync(() => second.Count == 2, "the one that stayed to be told").ConfigureAwait(true);
		Assert.Equal(1, first.Count);
		Assert.False(stream.Closed.IsCompleted);

		// The last one letting go closes it.
		two.Dispose();
		await stream.Closed.WaitAsync(_wait, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.Idle, "nothing to be followed").ConfigureAwait(true);
	}

	[Fact]
	public async Task OneStreamPerTab_FollowingAnotherInstanceClosesTheStreamOfTheFirst()
	{
		ScriptedEventStream first = new();
		ScriptedEventStream second = new();
		Queue<ScriptedEventStream> streams = new([first, second]);
		ApiClient.EventsResponse = () => streams.Dequeue().Response();
		await using WorkflowLiveService service = Create(push: true);
		Reads before = new();
		using IDisposable one = service.Subscribe("default", "i-1", before.HandleAsync);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 1, "the first stream to open").ConfigureAwait(true);
		await first.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => before.Count == 1, "the first read").ConfigureAwait(true);

		Reads after = new();
		using IDisposable two = service.Subscribe("default", "i-2", after.HandleAsync);

		await first.Closed.WaitAsync(_wait, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		await UntilAsync(() => ApiClient.EventStreamsOpened == 2, "the second stream to open").ConfigureAwait(true);
		await second.SendAsync(ScriptedEventStream.RESYNC).ConfigureAwait(true);
		await UntilAsync(() => after.Count == 1, "the instance that is followed to be read").ConfigureAwait(true);
		await second.SendAsync(ScriptedEventStream.Change("i-2")).ConfigureAwait(true);
		await UntilAsync(() => after.Count == 2, "the change of the instance that is followed to be read").ConfigureAwait(true);

		// The instance that was let go is not read again, and never more than one stream is open.
		Assert.Equal(1, before.Count);
		Assert.Equal(2, ApiClient.EventStreamsOpened);
	}
}
