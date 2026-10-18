// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipelines;
using System.Net.Http.Headers;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the client's reader of the events streams: it yields each item as soon as the server has written it and not when
/// the response ends, asks for <c>text/event-stream</c> and nothing else, skips what is no event, reads multi-line data,
/// and turns a refusal, or a response that is no stream, into an exception that says why.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
	Justification = "Ownership of every HttpResponseMessage transfers to the HttpClient that asked for it, and of every handler to the client built over it. Every instance here is process-local and short-lived for the duration of one test.")]
public sealed class WorkflowApiEventClientTests
{
	private const string RESYNC = "event: resync\ndata: {}\n\n";
	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(15);

	[Fact]
	public async Task Reader_YieldsAnItemBeforeTheResponseEnds()
	{
		Pipe pipe = new();
		using StubHandler network = new(_ => EventStream(pipe.Reader.AsStream()));
		using HttpClient http = new(network) { BaseAddress = new Uri("https://ops.example.test/") };
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);
		await using IAsyncEnumerator<WorkflowLiveEvent> events = Enumerate(api.WatchWorkflowEventsAsync("default", "order-1", TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

		// One frame is written and the stream is left open: the item is read while the response has no end.
		await WriteAsync(pipe, RESYNC).ConfigureAwait(true);
		Assert.Equal(WorkflowLiveEventKind.Resync, (await NextAsync(events).ConfigureAwait(true)).Kind);

		await WriteAsync(pipe, "event: change\ndata: {\"instanceId\":\"order-1\",\"executionId\":\"e-1\",\"kind\":\"Checkpointed\"}\n\n").ConfigureAwait(true);
		WorkflowLiveEvent change = await NextAsync(events).ConfigureAwait(true);
		Assert.Equal(new WorkflowLiveEvent { Kind = WorkflowLiveEventKind.Change, InstanceId = "order-1", ExecutionId = "e-1", ChangeKind = WorkflowChangeKindNames.CHECKPOINTED }, change);

		// Only when the server closes the stream does the sequence end, and it does so without an error.
		await pipe.Writer.CompleteAsync().ConfigureAwait(true);
		Assert.False(await events.MoveNextAsync().AsTask().WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task Reader_AsksForAnEventStream_AndNothingElse()
	{
		List<HttpRequestMessage> requests = [];
		using StubHandler network = new(request =>
		{
			requests.Add(request);
			return EventStream(new MemoryStream(Encoding.UTF8.GetBytes(RESYNC)));
		});
		using HttpClient http = new(network) { BaseAddress = new Uri("https://ops.example.test/_api/workflow/") };
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);
		CancellationToken ct = TestContext.Current.CancellationToken;

		await DrainAsync(api.WatchWorkflowEventsAsync("default", "order-1", ct)).ConfigureAwait(true);

		Assert.Equal(
			["https://ops.example.test/_api/workflow/v1/api/default/workflows/order-1/events"],
			requests.Select(static request => request.RequestUri!.AbsoluteUri));

		// The interface's own Accept: application/json is replaced, not added to: a forwarder takes the value as its cue.
		Assert.All(requests, static request =>
		{
			Assert.Equal(HttpMethod.Get, request.Method);
			Assert.Equal(["text/event-stream"], request.Headers.Accept.Select(static accept => accept.ToString()));
		});
	}

	[Fact]
	public async Task Reader_SkipsComments_AndEventsItDoesNotKnow_AndReadsMultiLineData()
	{
		string body =
			": keepalive\n\n"
			+ "data: sent with no event name\n\n"
			+ "event: weird\ndata: from a newer server\n\n"
			+ RESYNC
			+ ": another heartbeat\n\n"
			+ "event: change\ndata: {\"instanceId\":\"order-1\",\n"
			+ "data: \"executionId\":\"e-1\",\"kind\":\"Created\"}\n\n"
			+ "event: change\r\ndata: {\"instanceId\":\"order-2\",\"executionId\":\"e-2\",\"kind\":\"StepCompleted\"}\r\n\r\n";
		using StubHandler network = new(_ => EventStream(new MemoryStream(Encoding.UTF8.GetBytes(body))));
		using HttpClient http = new(network) { BaseAddress = new Uri("https://ops.example.test/") };
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		List<WorkflowLiveEvent> events = await DrainAsync(api.WatchWorkflowEventsAsync("default", "order-1", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(
			[
				WorkflowLiveEventKind.Resync,
				WorkflowLiveEventKind.Change,
				WorkflowLiveEventKind.Change,
			],
			events.Select(static item => item.Kind));
		Assert.Equal(("order-1", "e-1", WorkflowChangeKindNames.CREATED), (events[1].InstanceId, events[1].ExecutionId, events[1].ChangeKind));
		Assert.Equal(("order-2", "e-2", WorkflowChangeKindNames.STEP_COMPLETED), (events[2].InstanceId, events[2].ExecutionId, events[2].ChangeKind));
	}

	[Theory]
	[InlineData("event: change\ndata: not json\n\n")]
	[InlineData("event: change\ndata: [1,2]\n\n")]
	[InlineData("event: change\ndata: {\"instanceId\":\"a\",\"executionId\":\"e\"}\n\n")]
	[InlineData("event: change\ndata: {\"instanceId\":1,\"executionId\":\"e\",\"kind\":\"Created\"}\n\n")]
	public async Task Reader_AChangeItCannotRead_IsAResync_NotASkippedSignal(string frame)
	{
		ArgumentNullException.ThrowIfNull(frame);
		using StubHandler network = new(_ => EventStream(new MemoryStream(Encoding.UTF8.GetBytes(frame))));
		using HttpClient http = new(network) { BaseAddress = new Uri("https://ops.example.test/") };
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		WorkflowLiveEvent only = Assert.Single(await DrainAsync(api.WatchWorkflowEventsAsync("default", "order-1", TestContext.Current.CancellationToken)).ConfigureAwait(true));

		Assert.Equal(WorkflowLiveEventKind.Resync, only.Kind);
	}

	[Theory]
	[InlineData(HttpStatusCode.NotFound)]
	[InlineData(HttpStatusCode.NotImplemented)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.Forbidden)]
	public async Task Reader_ARefusal_IsAnHttpRequestException_NamingTheStatus(HttpStatusCode status)
	{
		using StubHandler network = new(_ => new HttpResponseMessage(status));
		using HttpClient http = new(network) { BaseAddress = new Uri("https://ops.example.test/") };
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(
			() => DrainAsync(api.WatchWorkflowEventsAsync("default", "order-1", TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Equal(status, exception.StatusCode);
	}

	[Fact]
	public async Task Reader_AResponseThatIsNoEventStream_IsAnHttpRequestException()
	{
		// A proxy's own page, answered with 200: read as a stream it would be one that never says anything.
		using StubHandler network = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>sign in</html>", Encoding.UTF8, "text/html") });
		using HttpClient http = new(network) { BaseAddress = new Uri("https://ops.example.test/") };
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(
			() => DrainAsync(api.WatchWorkflowEventsAsync("default", "order-1", TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Contains("not an event stream", exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.StatusCode);
	}

	[Fact]
	public async Task Reader_IsNotBoundByTheTimeoutOfTheHttpClient()
	{
		Pipe pipe = new();
		using StubHandler network = new(_ => EventStream(pipe.Reader.AsStream()));
		using HttpClient http = new(network) { BaseAddress = new Uri("https://ops.example.test/"), Timeout = TimeSpan.FromMilliseconds(200) };
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);
		await using IAsyncEnumerator<WorkflowLiveEvent> events = Enumerate(api.WatchWorkflowEventsAsync("default", "order-1", TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

		await WriteAsync(pipe, RESYNC).ConfigureAwait(true);
		_ = await NextAsync(events).ConfigureAwait(true);

		// Three times the timeout passes with the stream open and quiet, and the next item still arrives.
		await Task.Delay(600, TestContext.Current.CancellationToken).ConfigureAwait(true);
		await WriteAsync(pipe, "event: change\ndata: {\"instanceId\":\"a\",\"executionId\":\"e\",\"kind\":\"Created\"}\n\n").ConfigureAwait(true);

		Assert.Equal(WorkflowLiveEventKind.Change, (await NextAsync(events).ConfigureAwait(true)).Kind);
	}

	[Fact]
	public async Task Reader_DisposesTheResponse_WhenTheEnumerationIsLeftEarly()
	{
		TrackedStream body = new(Encoding.UTF8.GetBytes(RESYNC + RESYNC));
		using StubHandler network = new(_ => EventStream(body));
		using HttpClient http = new(network) { BaseAddress = new Uri("https://ops.example.test/") };
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		await foreach (WorkflowLiveEvent first in api.WatchWorkflowEventsAsync("default", "order-1", TestContext.Current.CancellationToken).ConfigureAwait(true))
		{
			Assert.Equal(WorkflowLiveEventKind.Resync, first.Kind);
			break;
		}

		Assert.True(body.Disposed);
	}

	[Fact]
	public void TheReaders_RefuseWhatCannotBeSent()
	{
		using StubHandler network = new(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
		using HttpClient http = new(network) { BaseAddress = new Uri("https://ops.example.test/") };
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		CancellationToken ct = TestContext.Current.CancellationToken;

		_ = Assert.Throws<ArgumentNullException>(() => WorkflowApiEventExtensions.WatchWorkflowEventsAsync(null!, "default", "order-1", ct));
		_ = Assert.Throws<ArgumentException>(() => api.WatchWorkflowEventsAsync(" ", "order-1", ct));
		_ = Assert.Throws<ArgumentException>(() => api.WatchWorkflowEventsAsync("default", "", ct));
	}

	[Fact]
	public async Task Reader_AgainstTheApi_YieldsEachSignalBeforeTheStreamEnds_AndCancellingEndsTheWatch()
	{
		FakeChangeFeedWorkflowStore store = new() { Snapshot = Snapshot("order-1") };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await using IAsyncEnumerator<WorkflowLiveEvent> events = Enumerate(api.WatchWorkflowEventsAsync("default", "order-1", cancellation.Token), cancellation.Token);

		// The call returned while the response is open: Refit hands the response over at its headers.
		Assert.Equal(WorkflowLiveEventKind.Resync, (await NextAsync(events).ConfigureAwait(true)).Kind);

		store.Emit(new WorkflowChange { InstanceId = "order-1", ExecutionId = "e-1", Kind = WorkflowChangeKind.StepClaimed });
		Assert.Equal(WorkflowChangeKindNames.STEP_CLAIMED, (await NextAsync(events).ConfigureAwait(true)).ChangeKind);

		store.Emit(new WorkflowChange { InstanceId = "order-1", ExecutionId = "e-1", Kind = WorkflowChangeKind.StepCompleted });
		Assert.Equal(WorkflowChangeKindNames.STEP_COMPLETED, (await NextAsync(events).ConfigureAwait(true)).ChangeKind);

		Task<bool> waiting = events.MoveNextAsync().AsTask();
		await cancellation.CancelAsync().ConfigureAwait(true);

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(_wait, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		await store.FirstWatchDisposed.WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal("order-1", Assert.Single(store.Filters).InstanceId);
	}

	[Fact]
	public async Task Reader_OverARealSocket_YieldsEachSignalAsItIsWritten_AndDroppingTheConnectionDisposesTheWatch()
	{
		// Kestrel and a socket, not the in-memory test server: nothing in front of the response could hide a buffer.
		FakeChangeFeedWorkflowStore store = new() { Snapshot = Snapshot("order-1") };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		Uri baseAddress = factory.StartOnRealKestrelServer(store, new FakeWorkflowClient());
		using HttpClient http = new() { BaseAddress = baseAddress };
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await using IAsyncEnumerator<WorkflowLiveEvent> events = Enumerate(api.WatchWorkflowEventsAsync("default", "order-1", cancellation.Token), cancellation.Token);

		Assert.Equal(WorkflowLiveEventKind.Resync, (await NextAsync(events).ConfigureAwait(true)).Kind);

		store.Emit(new WorkflowChange { InstanceId = "order-1", ExecutionId = "e-1", Kind = WorkflowChangeKind.Checkpointed });
		Assert.Equal(WorkflowChangeKindNames.CHECKPOINTED, (await NextAsync(events).ConfigureAwait(true)).ChangeKind);

		store.Emit(new WorkflowChange { InstanceId = "order-1", ExecutionId = "e-1", Kind = WorkflowChangeKind.StepCompleted });
		Assert.Equal(WorkflowChangeKindNames.STEP_COMPLETED, (await NextAsync(events).ConfigureAwait(true)).ChangeKind);

		// The reader goes away: the socket closes, and the server lets the feed's enumerator go.
		await cancellation.CancelAsync().ConfigureAwait(true);
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => events.MoveNextAsync().AsTask().WaitAsync(_wait, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		await store.FirstWatchDisposed.WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	[Fact]
	public async Task Reader_AgainstTheApi_AnUnknownInstance_IsA404()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeChangeFeedWorkflowStore());
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(
			() => DrainAsync(api.WatchWorkflowEventsAsync("default", "nobody", TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, exception.StatusCode);
	}

	[Fact]
	public async Task Reader_AgainstTheApi_AStoreWithoutAChangeFeed_IsA501()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore { Snapshot = Snapshot("order-1") });
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(
			() => DrainAsync(api.WatchWorkflowEventsAsync("default", "order-1", TestContext.Current.CancellationToken))).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, exception.StatusCode);
	}

	[Fact]
	public void TheKindNames_AreTheEnginesKindsLessTheResync()
	{
		string[] named = [.. typeof(WorkflowChangeKindNames)
			.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Select(static field => (string)field.GetRawConstantValue()!)
			.Order(StringComparer.Ordinal)];

		Assert.Equal(
			Enum.GetNames<WorkflowChangeKind>().Where(static name => name != nameof(WorkflowChangeKind.ResyncRequired)).Order(StringComparer.Ordinal),
			named);
	}

	private static WorkflowSnapshot Snapshot(string instanceId) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "e-1" },
		Name = "Order",
		Status = WorkflowStatus.Running,
	};

	private static IAsyncEnumerator<WorkflowLiveEvent> Enumerate(IAsyncEnumerable<WorkflowLiveEvent> events, CancellationToken cancellationToken)
		=> events.GetAsyncEnumerator(cancellationToken);

	private static async Task<WorkflowLiveEvent> NextAsync(IAsyncEnumerator<WorkflowLiveEvent> events)
	{
		Assert.True(await events.MoveNextAsync().AsTask().WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(false));
		return events.Current;
	}

	private static async Task<List<WorkflowLiveEvent>> DrainAsync(IAsyncEnumerable<WorkflowLiveEvent> events)
	{
		List<WorkflowLiveEvent> items = [];
		await foreach (WorkflowLiveEvent item in events.ConfigureAwait(false))
		{
			items.Add(item);
		}

		return items;
	}

	private static async Task WriteAsync(Pipe pipe, string text)
		=> _ = await pipe.Writer.WriteAsync(Encoding.UTF8.GetBytes(text), TestContext.Current.CancellationToken).ConfigureAwait(false);

	private static HttpResponseMessage EventStream(Stream body) => new(HttpStatusCode.OK)
	{
		Content = new StreamContent(body) { Headers = { ContentType = new MediaTypeHeaderValue("text/event-stream") } },
	};

	/// <summary>Answers every request with whatever a function makes of it.</summary>
	private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromResult(answer(request));
	}

	/// <summary>A stream of fixed bytes that notes when it is disposed.</summary>
	private sealed class TrackedStream(byte[] bytes) : MemoryStream(bytes)
	{
		public bool Disposed { get; private set; }

		protected override void Dispose(bool disposing)
		{
			Disposed = true;
			base.Dispose(disposing);
		}
	}
}
