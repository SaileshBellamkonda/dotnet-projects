// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipelines;
using System.Net.Http.Headers;
using System.Text;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves <see cref="HttpWorkflowStore"/>'s change feed against a fake <see cref="IWorkflowStoreApiClient"/> whose events
/// stream the test writes by hand: the server's resync is passed on, each signal is available when it is written, a lost
/// connection is made good by connecting again behind a growing pause, a server that cannot follow changes is told once
/// and then left alone, and cancelling, stopping and disposing end a watch the way the facet promises.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
	Justification = "Ownership of the HttpClient and of every HttpResponseMessage transfers into the store and the watch, which the analyzer does not trace. Every instance here is process-local and short-lived for the duration of one test.")]
public sealed class HttpWorkflowStoreChangeFeedTests
{
	private const string RESYNC = "event: resync\ndata: {}\n\n";
	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(15);

	[Fact]
	public async Task Watch_PassesOnTheServersResyncFirst_AndEachSignalAsItIsWritten()
	{
		FakeWorkflowStoreApiClient client = new();
		EventsStream stream = new();
		client.ScriptEventsOpen(_ => Task.FromResult(stream.Response()));
		using HttpWorkflowStore store = Store(client);
		await using IAsyncEnumerator<WorkflowChange> watch = Watch(store, new WorkflowChangeFilter());

		// A heartbeat, an event of a newer server and an event with no name come first and say nothing to a reader.
		await stream.WriteAsync(": keepalive\n\nevent: weird\ndata: x\n\ndata: unnamed\n\n" + RESYNC).ConfigureAwait(true);
		Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch).ConfigureAwait(true)).Kind);

		// Written one at a time, with the stream open: each is read before the next one exists.
		await stream.WriteAsync(ChangeFrame("order-1", "e-1", "Checkpointed")).ConfigureAwait(true);
		Assert.Equal(Change("order-1", "e-1", WorkflowChangeKind.Checkpointed), await NextAsync(watch).ConfigureAwait(true));
		await stream.WriteAsync(ChangeFrame("order-2", "e-2", "StepClaimed")).ConfigureAwait(true);
		Assert.Equal(Change("order-2", "e-2", WorkflowChangeKind.StepClaimed), await NextAsync(watch).ConfigureAwait(true));

		_ = Assert.Single(client.OpenedInstanceIds);
	}

	[Fact]
	public async Task Watch_AsksTheServerForTheInstanceItFollows_AndDropsWhatIsNotItsOwn()
	{
		FakeWorkflowStoreApiClient client = new();
		EventsStream stream = new();
		client.ScriptEventsOpen(_ => Task.FromResult(stream.Response()));
		using HttpWorkflowStore store = Store(client);
		await using IAsyncEnumerator<WorkflowChange> watch = Watch(store, new WorkflowChangeFilter { InstanceId = "order-1" });

		// A server that ignored the instance would send another's change; it is not passed on.
		await stream.WriteAsync(RESYNC + ChangeFrame("order-2", "e-2", "Created") + ChangeFrame("order-1", "e-1", "Created")).ConfigureAwait(true);

		Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch).ConfigureAwait(true)).Kind);
		Assert.Equal(Change("order-1", "e-1", WorkflowChangeKind.Created), await NextAsync(watch).ConfigureAwait(true));
		Assert.Equal(["order-1"], client.OpenedInstanceIds);
	}

	[Theory]
	[InlineData("event: change\ndata: not json\n\n")]
	[InlineData("event: change\ndata: {\"instanceId\":\"a\"}\n\n")]
	[InlineData("event: change\ndata: {\"instanceId\":\"a\",\"executionId\":\"e\",\"kind\":\"Teleported\"}\n\n")]
	[InlineData("event: change\ndata: {\"instanceId\":\"a\",\"executionId\":\"e\",\"kind\":\"ResyncRequired\"}\n\n")]
	public async Task Watch_AChangeItCannotRead_IsAResync(string frame)
	{
		ArgumentNullException.ThrowIfNull(frame);
		FakeWorkflowStoreApiClient client = new();
		EventsStream stream = new();
		client.ScriptEventsOpen(_ => Task.FromResult(stream.Response()));
		using HttpWorkflowStore store = Store(client);
		await using IAsyncEnumerator<WorkflowChange> watch = Watch(store, new WorkflowChangeFilter());
		await stream.WriteAsync(RESYNC + frame).ConfigureAwait(true);

		Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch).ConfigureAwait(true)).Kind);

		// Not skipped: it says something changed, so the one answer that cannot miss it is to read again.
		Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch).ConfigureAwait(true)).Kind);
	}

	[Fact]
	public async Task Watch_AfterACleanClose_ConnectsAgain_AndHasExactlyOneResyncPerConnection()
	{
		FakeWorkflowStoreApiClient client = new();
		EventsStream first = new();
		EventsStream second = new();
		client.ScriptEventsOpen(_ => Task.FromResult(first.Response()));
		client.ScriptEventsOpen(_ => Task.FromResult(second.Response()));
		using HttpWorkflowStore store = Store(client);
		await using IAsyncEnumerator<WorkflowChange> watch = Watch(store, new WorkflowChangeFilter());

		await first.WriteAsync(RESYNC).ConfigureAwait(true);
		Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch).ConfigureAwait(true)).Kind);

		// The server stops: the stream ends, and a watch does not end with it or fail.
		first.End();
		await second.WriteAsync(RESYNC + ChangeFrame("order-1", "e-1", "Created")).ConfigureAwait(true);

		// The second connection's own resync, and none that the store made up in between.
		Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch).ConfigureAwait(true)).Kind);
		Assert.Equal(Change("order-1", "e-1", WorkflowChangeKind.Created), await NextAsync(watch).ConfigureAwait(true));
		Assert.Equal(2, client.OpenedInstanceIds.Count);
	}

	[Fact]
	public async Task Watch_AfterABrokenStream_ConnectsAgain()
	{
		FakeWorkflowStoreApiClient client = new();
		EventsStream first = new();
		EventsStream second = new();
		client.ScriptEventsOpen(_ => Task.FromResult(first.Response()));
		client.ScriptEventsOpen(_ => Task.FromResult(second.Response()));
		using HttpWorkflowStore store = Store(client);
		await using IAsyncEnumerator<WorkflowChange> watch = Watch(store, new WorkflowChangeFilter());

		await first.WriteAsync(RESYNC).ConfigureAwait(true);
		_ = await NextAsync(watch).ConfigureAwait(true);
		first.Fail();
		await second.WriteAsync(RESYNC).ConfigureAwait(true);

		Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch).ConfigureAwait(true)).Kind);
		Assert.Equal(2, client.OpenedInstanceIds.Count);
	}

	[Fact]
	public async Task Watch_AfterATransportFailureAndAServerError_ConnectsAgain_BehindAGrowingPause()
	{
		FakeWorkflowStoreApiClient client = new();
		EventsStream stream = new();
		EventsStream next = new();
		client.ScriptEventsOpen(_ => throw new HttpRequestException("Connection refused."));
		client.ScriptEventsOpen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
		client.ScriptEventsOpen(_ => throw new HttpRequestException("Connection refused."));
		client.ScriptEventsOpen(_ => throw new HttpRequestException("Connection refused."));
		client.ScriptEventsOpen(_ => Task.FromResult(stream.Response()));
		client.ScriptEventsOpen(_ => Task.FromResult(next.Response()));
		ImmediateTimeProvider time = new();
		using HttpWorkflowStore store = Store(client, time, maxReconnectDelay: TimeSpan.FromSeconds(3));
		await using IAsyncEnumerator<WorkflowChange> watch = Watch(store, new WorkflowChangeFilter());
		await stream.WriteAsync(RESYNC).ConfigureAwait(true);

		// Nothing was delivered until the fifth connection, and no resync was made up for the four that failed.
		Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch).ConfigureAwait(true)).Kind);
		Assert.Equal([1, 2, 3, 3], time.Delays.Select(static delay => (int)delay.TotalSeconds));

		// A connection that delivered something starts the pauses again.
		stream.End();
		await next.WriteAsync(RESYNC).ConfigureAwait(true);
		_ = await NextAsync(watch).ConfigureAwait(true);
		Assert.Equal([1, 2, 3, 3, 1], time.Delays.Select(static delay => (int)delay.TotalSeconds));
	}

	[Theory]
	[InlineData(HttpStatusCode.NotFound, "text/plain")]
	[InlineData(HttpStatusCode.NotImplemented, "application/problem+json")]
	[InlineData(HttpStatusCode.OK, "text/html")]
	public async Task Watch_AgainstAServerThatCannotFollowChanges_IsToldToReadOnce_AndThenHearsNothing(HttpStatusCode status, string contentType)
	{
		FakeWorkflowStoreApiClient client = new();
		EventsStream stream = new();
		client.ScriptEventsOpen(_ => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("nope", Encoding.UTF8, contentType) }));
		client.ScriptEventsOpen(_ => Task.FromResult(stream.Response()));
		ImmediateTimeProvider time = new();
		using HttpWorkflowStore store = Store(client, time);
		await using IAsyncEnumerator<WorkflowChange> watch = Watch(store, new WorkflowChangeFilter());

		// The contract of a watch holds: its first item is a resync, though nothing was connected.
		Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch).ConfigureAwait(true)).Kind);
		_ = Assert.Single(client.OpenedInstanceIds);

		// Then the server is asked again, after five minutes and not before, and one that was upgraded in the meantime is
		// followed from there: its first connection's resync is what makes good what was not signalled.
		await stream.WriteAsync(RESYNC + ChangeFrame("order-1", "e-1", "Created")).ConfigureAwait(true);
		Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(watch).ConfigureAwait(true)).Kind);
		Assert.Equal(Change("order-1", "e-1", WorkflowChangeKind.Created), await NextAsync(watch).ConfigureAwait(true));
		Assert.Equal([TimeSpan.FromMinutes(5)], time.Delays);
	}

	[Theory]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.BadRequest)]
	public async Task Watch_AServerThatRefusesTheKey_EndsTheWatchWithAnError_InsteadOfRetrying(HttpStatusCode status)
	{
		FakeWorkflowStoreApiClient client = new();
		client.ScriptEventsOpen(_ => Task.FromResult(new HttpResponseMessage(status)));
		using HttpWorkflowStore store = Store(client);
		await using IAsyncEnumerator<WorkflowChange> watch = Watch(store, new WorkflowChangeFilter());

		WorkflowStoreException exception = await Assert.ThrowsAsync<WorkflowStoreException>(() => NextAsync(watch)).ConfigureAwait(true);

		Assert.Contains("refused the change stream", exception.Message, StringComparison.Ordinal);
		Assert.Equal(status.ToString(), exception.ProviderErrorCode);
		_ = Assert.Single(client.OpenedInstanceIds);
	}

	[Fact]
	public async Task Watch_WhenTheTokenIsCanceledWhileConnected_ThrowsOperationCanceled()
	{
		FakeWorkflowStoreApiClient client = new();
		EventsStream stream = new();
		client.ScriptEventsOpen(_ => Task.FromResult(stream.Response()));
		using HttpWorkflowStore store = Store(client);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await using IAsyncEnumerator<WorkflowChange> watch = store.WatchAsync(new WorkflowChangeFilter(), cancellation.Token).GetAsyncEnumerator(cancellation.Token);
		await stream.WriteAsync(RESYNC).ConfigureAwait(true);
		_ = await NextAsync(watch).ConfigureAwait(true);

		Task<bool> waiting = watch.MoveNextAsync().AsTask();
		await cancellation.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(_wait, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Watch_WhenTheTokenIsCanceledWhilePausing_ThrowsOperationCanceled()
	{
		FakeWorkflowStoreApiClient client = new();
		client.ScriptEventsOpen(_ => throw new HttpRequestException("Connection refused."));
		using HttpWorkflowStore store = Store(client, reconnectDelay: TimeSpan.FromMinutes(10), maxReconnectDelay: TimeSpan.FromMinutes(10));
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await using IAsyncEnumerator<WorkflowChange> watch = store.WatchAsync(new WorkflowChangeFilter(), cancellation.Token).GetAsyncEnumerator(cancellation.Token);

		// The first connection failed, and the watch waits ten minutes to try the next.
		Task<bool> waiting = watch.MoveNextAsync().AsTask();
		await WaitUntilAsync(() => client.OpenedInstanceIds.Count == 1).ConfigureAwait(true);
		await cancellation.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(_wait, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task StopAsync_EndsEveryWatchWithoutAnError_AndALaterWatchRuns()
	{
		FakeWorkflowStoreApiClient client = new();
		EventsStream first = new();
		EventsStream second = new();
		client.ScriptEventsOpen(_ => Task.FromResult(first.Response()));
		client.ScriptEventsOpen(_ => Task.FromResult(second.Response()));
		using HttpWorkflowStore store = Store(client);
		await using IAsyncEnumerator<WorkflowChange> watch = Watch(store, new WorkflowChangeFilter());
		await first.WriteAsync(RESYNC).ConfigureAwait(true);
		_ = await NextAsync(watch).ConfigureAwait(true);

		Task<bool> waiting = watch.MoveNextAsync().AsTask();
		await store.StopAsync(isForced: true, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.False(await waiting.WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true));

		await second.WriteAsync(RESYNC).ConfigureAwait(true);
		await using IAsyncEnumerator<WorkflowChange> later = Watch(store, new WorkflowChangeFilter());
		Assert.Equal(WorkflowChangeKind.ResyncRequired, (await NextAsync(later).ConfigureAwait(true)).Kind);
	}

	[Fact]
	public async Task Dispose_EndsEveryWatchWithoutAnError_AndLaterWatchesAreRefused()
	{
		FakeWorkflowStoreApiClient client = new();
		EventsStream stream = new();
		client.ScriptEventsOpen(_ => Task.FromResult(stream.Response()));
		HttpWorkflowStore store = Store(client);
		await using IAsyncEnumerator<WorkflowChange> watch = Watch(store, new WorkflowChangeFilter());
		await stream.WriteAsync(RESYNC).ConfigureAwait(true);
		_ = await NextAsync(watch).ConfigureAwait(true);

		Task<bool> waiting = watch.MoveNextAsync().AsTask();
		await store.DisposeAsync().ConfigureAwait(true);

		Assert.False(await waiting.WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true));
		_ = Assert.Throws<ObjectDisposedException>(() => store.WatchAsync(new WorkflowChangeFilter(), TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task StopAsync_AfterDispose_Completes_AndDisposingTwiceIsHarmless()
	{
		HttpWorkflowStore store = Store(new FakeWorkflowStoreApiClient());

		await store.DisposeAsync().ConfigureAwait(true);

		// Stopping a store that is gone has never failed, and does not start to now.
		await store.StopAsync(isForced: true, TestContext.Current.CancellationToken).ConfigureAwait(true);
		await store.DisposeAsync().ConfigureAwait(true);
	}

	[Fact]
	public void Watch_RefusesAMissingFilter_AndABlankInstance()
	{
		using HttpWorkflowStore store = Store(new FakeWorkflowStoreApiClient());

		_ = Assert.Throws<ArgumentNullException>(() => store.WatchAsync(null!, TestContext.Current.CancellationToken));
		_ = Assert.Throws<ArgumentException>(() => store.WatchAsync(new WorkflowChangeFilter { InstanceId = " " }, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task TheClient_AsksTheStorePlaneForAnEventStream_OfTheHubOrOfOneInstance()
	{
		List<HttpRequestMessage> requests = [];
		using StubHandler network = new(request =>
		{
			requests.Add(request);
			return new HttpResponseMessage(HttpStatusCode.NotImplemented);
		});
		using HttpClient http = new(network) { BaseAddress = new Uri("https://workflow.test/") };
		IWorkflowStoreApiClient api = RestService.ForGenerated<IWorkflowStoreApiClient>(http, new RefitSettings());
		CancellationToken ct = TestContext.Current.CancellationToken;

		using HttpResponseMessage hub = await api.OpenChangesAsync("hub", cancellationToken: ct).ConfigureAwait(true);
		using HttpResponseMessage one = await api.OpenChangesAsync("hub", "a b", ct).ConfigureAwait(true);

		// A route of the store plane, so that the store's key needs the store scope and nothing else.
		Assert.Equal(
			["https://workflow.test/v1/api/hub/store/changes", "https://workflow.test/v1/api/hub/store/changes?instanceId=a%20b"],
			requests.Select(static request => request.RequestUri!.AbsoluteUri));

		// The interface's own Accept: application/json is replaced, not added to: a forwarder takes the value as its cue.
		Assert.All(requests, static request => Assert.Equal(["text/event-stream"], request.Headers.Accept.Select(static accept => accept.ToString())));
	}

	[Fact]
	public void TheStore_IsAChangeFeed_SoTheConformanceCasesDoNotSkip()
	{
		// The conformance kit skips every change feed case for a store that is not one.
		using HttpWorkflowStore store = Store(new FakeWorkflowStoreApiClient());

		Assert.IsAssignableFrom<IWorkflowChangeFeed>(store);
	}

	private static HttpWorkflowStore Store(
		FakeWorkflowStoreApiClient client,
		TimeProvider? time = null,
		TimeSpan? reconnectDelay = null,
		TimeSpan? maxReconnectDelay = null)
		=> new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5))
		{
			TimeProvider = time ?? TimeProvider.System,
			ChangeFeedReconnectDelay = reconnectDelay ?? TimeSpan.FromSeconds(1),
			ChangeFeedMaxReconnectDelay = maxReconnectDelay ?? TimeSpan.FromSeconds(30),
		};

	private static IAsyncEnumerator<WorkflowChange> Watch(HttpWorkflowStore store, WorkflowChangeFilter filter)
		=> store.WatchAsync(filter, TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);

	private static async Task<WorkflowChange> NextAsync(IAsyncEnumerator<WorkflowChange> watch)
	{
		Assert.True(await watch.MoveNextAsync().AsTask().WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(false));
		return watch.Current;
	}

	private static WorkflowChange Change(string instanceId, string executionId, WorkflowChangeKind kind)
		=> new() { InstanceId = instanceId, ExecutionId = executionId, Kind = kind };

	private static string ChangeFrame(string instanceId, string executionId, string kind)
		=> $"event: change\ndata: {{\"instanceId\":\"{instanceId}\",\"executionId\":\"{executionId}\",\"kind\":\"{kind}\"}}\n\n";

	private static async Task WaitUntilAsync(Func<bool> condition)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(_wait);
		while (!condition())
		{
			await Task.Delay(10, timeout.Token).ConfigureAwait(false);
		}
	}

	/// <summary>Answers every request with whatever a function makes of it.</summary>
	private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromResult(answer(request));
	}

	/// <summary>An events stream the test writes by hand, handed out as the response of one open.</summary>
	private sealed class EventsStream
	{
		private readonly Pipe _pipe = new();

		public HttpResponseMessage Response() => new(HttpStatusCode.OK)
		{
			Content = new StreamContent(_pipe.Reader.AsStream())
			{
				Headers = { ContentType = new MediaTypeHeaderValue("text/event-stream") },
			},
		};

		public async Task WriteAsync(string text)
			=> _ = await _pipe.Writer.WriteAsync(Encoding.UTF8.GetBytes(text), TestContext.Current.CancellationToken).ConfigureAwait(false);

		/// <summary>Closes the stream the way a server that stops does.</summary>
		public void End() => _pipe.Writer.Complete();

		/// <summary>Breaks the stream the way a lost connection does.</summary>
		public void Fail() => _pipe.Writer.Complete(new IOException("The connection was reset."));
	}

	/// <summary>A clock on which every timer is due at once, recording how long it was asked to wait.</summary>
	private sealed class ImmediateTimeProvider : TimeProvider
	{
		private readonly Lock _lock = new();
		private readonly List<TimeSpan> _delays = [];

		public IReadOnlyList<TimeSpan> Delays
		{
			get
			{
				lock (_lock)
				{
					return [.. _delays];
				}
			}
		}

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			lock (_lock)
			{
				_delays.Add(dueTime);
			}

			_ = ThreadPool.UnsafeQueueUserWorkItem(_ => callback(state), null);
			return new SpentTimer();
		}

		private sealed class SpentTimer : ITimer
		{
			public bool Change(TimeSpan dueTime, TimeSpan period) => true;

			public void Dispose()
			{
			}

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}
}
