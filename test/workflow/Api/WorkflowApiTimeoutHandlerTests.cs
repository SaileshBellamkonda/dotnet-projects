// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Covers <see cref="WorkflowApiTimeoutHandler"/>: it gives up on an API that does not answer, as a failure the screens
/// show and not as a cancellation they ignore, and it leaves everything else alone.
/// </summary>
/// <remarks>The clock is a <see cref="ManualTimeProvider"/>, so no test waits for a timeout.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2025:Do not pass 'IDisposable' instances into unawaited tasks",
	Justification = "Each test awaits the request it starts, directly or through Assert.ThrowsAsync, before it ends and the request is disposed.")]
public sealed class WorkflowApiTimeoutHandlerTests
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan _longTimeout = TimeSpan.FromMinutes(10);

	[Fact]
	public async Task AnApiThatNeverAnswers_FailsAtTheTimeoutAsAFailureToReachIt()
	{
		ManualTimeProvider clock = new();
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, clock) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = JsonRequest();

		Task<HttpResponseMessage> call = invoker.SendAsync(request, TestContext.Current.CancellationToken);
		await api.Started.ConfigureAwait(true);

		clock.Advance(_timeout - TimeSpan.FromMilliseconds(1));
		Assert.False(call.IsCompleted);

		clock.Advance(TimeSpan.FromMilliseconds(1));
		HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => call).ConfigureAwait(true);

		// A failure to reach the API, which every screen shows with a way to try again: not a cancellation, which a screen
		// reads as the user having left.
		const string Message = "The workflow API did not answer within 30 seconds.";
		Assert.Equal(Message, error.Message);
		Assert.Null(error.StatusCode);
		WorkflowApiTimeoutException timeout = Assert.IsType<WorkflowApiTimeoutException>(error.InnerException);
		Assert.Equal(Message, timeout.Message);
		Assert.Equal(_timeout, timeout.Limit);
		Assert.Equal("30 seconds", timeout.WaitedFor);
		Assert.IsAssignableFrom<OperationCanceledException>(timeout.InnerException);
		Assert.Equal(0, clock.PendingTimers);
	}

	[Fact]
	public async Task TheTimeout_EndsTheRequestSentOnToTheApi_SoItIsNotLeftRunning()
	{
		ManualTimeProvider clock = new();
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, clock) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = JsonRequest();

		Task<HttpResponseMessage> call = invoker.SendAsync(request, TestContext.Current.CancellationToken);
		await api.Started.ConfigureAwait(true);
		Assert.False(api.LastToken.IsCancellationRequested);

		clock.Advance(_timeout);
		await Assert.ThrowsAsync<HttpRequestException>(() => call).ConfigureAwait(true);

		Assert.True(api.LastToken.IsCancellationRequested);
	}

	[Fact]
	public async Task ACancellationByTheCaller_StaysACancellation()
	{
		ManualTimeProvider clock = new();
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, clock) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = JsonRequest();
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		Task<HttpResponseMessage> call = invoker.SendAsync(request, caller.Token);
		await api.Started.ConfigureAwait(true);
		await caller.CancelAsync().ConfigureAwait(true);

		Exception error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call).ConfigureAwait(true);

		Assert.IsNotType<HttpRequestException>(error);
		Assert.Equal(0, clock.PendingTimers);
	}

	[Fact]
	public async Task WhenTheCallerCancelsAndTheTimeoutRunsOutToo_TheCallerWins()
	{
		// The caller gave up first, so nobody is left to be told that the API was slow; the screen has to stay silent.
		ManualTimeProvider clock = new();
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, clock) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = JsonRequest();
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		Task<HttpResponseMessage> call = invoker.SendAsync(request, caller.Token);
		await api.Started.ConfigureAwait(true);
		await caller.CancelAsync().ConfigureAwait(true);
		clock.Advance(_timeout);

		Exception error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call).ConfigureAwait(true);

		Assert.IsNotType<HttpRequestException>(error);
	}

	[Fact]
	public async Task ACancellationThatTheInnerHandlerRaisedItself_IsNotReportedAsTheTimeout()
	{
		using ThrowingHandler api = new(new TaskCanceledException("The connection attempt timed out."));
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, new ManualTimeProvider()) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = JsonRequest();

		Exception error = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => invoker.SendAsync(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal("The connection attempt timed out.", error.Message);
	}

	[Fact]
	public async Task AnAnswerThatArrivesInTime_IsReturnedAsItIs_AndTheTimerIsReleased()
	{
		ManualTimeProvider clock = new();
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, clock) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = JsonRequest();
		using HttpResponseMessage answer = new(HttpStatusCode.OK);

		Task<HttpResponseMessage> call = invoker.SendAsync(request, TestContext.Current.CancellationToken);
		await api.Started.ConfigureAwait(true);
		clock.Advance(TimeSpan.FromSeconds(29));
		api.Respond(answer);

		using HttpResponseMessage response = await call.ConfigureAwait(true);

		Assert.Same(answer, response);
		Assert.Equal(0, clock.PendingTimers);

		// Nothing is left to cut it later.
		clock.Advance(TimeSpan.FromMinutes(5));
		Assert.False(api.LastToken.IsCancellationRequested);
	}

	[Fact]
	public async Task AnApiThatFailsOnItsOwn_IsNotChanged()
	{
		using ThrowingHandler api = new(new HttpRequestException("Connection refused."));
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, new ManualTimeProvider()) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = JsonRequest();

		HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(
			() => invoker.SendAsync(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal("Connection refused.", error.Message);
		Assert.Null(error.InnerException);
	}

	[Theory]
	[InlineData("text/event-stream")]
	[InlineData("TEXT/Event-Stream")]
	[InlineData("application/json, text/event-stream;q=0.5")]
	public async Task ARequestForAnEventStream_PassesThroughUntouched(string accept)
	{
		// The stream stays open by design, so a limit on the wait would end every live view.
		ManualTimeProvider clock = new();
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, clock) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = new(HttpMethod.Get, "https://workflow.test/v1/api/default/workflows/order-1/events");
		Assert.True(request.Headers.TryAddWithoutValidation("Accept", accept));
		using HttpResponseMessage stream = new(HttpStatusCode.OK);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		Task<HttpResponseMessage> call = invoker.SendAsync(request, caller.Token);
		await api.Started.ConfigureAwait(true);

		Assert.Equal(caller.Token, api.LastToken);
		Assert.Equal(0, clock.PendingTimers);

		clock.Advance(WorkflowApiClientOptions.MaximumRequestTimeout * 2);
		Assert.False(call.IsCompleted);

		api.Respond(stream);
		using HttpResponseMessage response = await call.ConfigureAwait(true);

		Assert.Same(stream, response);
	}

	[Fact]
	public async Task ARequestForAnEventStream_IsStillEndedByTheCallersCancellation()
	{
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, new ManualTimeProvider()) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = new(HttpMethod.Get, "https://workflow.test/v1/api/default/workflows/order-1/events");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		Task<HttpResponseMessage> call = invoker.SendAsync(request, caller.Token);
		await api.Started.ConfigureAwait(true);
		await caller.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(1.0, "The workflow API did not answer within 1 second.")]
	[InlineData(30.0, "The workflow API did not answer within 30 seconds.")]
	[InlineData(90.5, "The workflow API did not answer within 90.5 seconds.")]
	[InlineData(600.0, "The workflow API did not answer within 600 seconds.")]
	public async Task TheMessage_NamesTheConfiguredWait(double seconds, string expected)
	{
		ManualTimeProvider clock = new();
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(TimeSpan.FromSeconds(seconds), _longTimeout, clock) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = JsonRequest();

		Task<HttpResponseMessage> call = invoker.SendAsync(request, TestContext.Current.CancellationToken);
		await api.Started.ConfigureAwait(true);
		clock.Advance(TimeSpan.FromSeconds(seconds));

		HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => call).ConfigureAwait(true);

		Assert.Equal(expected, error.Message);
	}

	[Fact]
	public async Task ARequestMarkedLong_WaitsForTheLongTimeout_NotTheStandardOne()
	{
		ManualTimeProvider clock = new();
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, clock) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = JsonRequest(markedLong: true);

		Task<HttpResponseMessage> call = invoker.SendAsync(request, TestContext.Current.CancellationToken);
		await api.Started.ConfigureAwait(true);

		// Past the standard limit, and past every other limit short of the long one.
		clock.Advance(_timeout);
		clock.Advance(_longTimeout - _timeout - TimeSpan.FromMilliseconds(1));
		Assert.False(call.IsCompleted);

		clock.Advance(TimeSpan.FromMilliseconds(1));
		HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => call).ConfigureAwait(true);

		Assert.Equal("The workflow API did not answer within 600 seconds.", error.Message);
		WorkflowApiTimeoutException timeout = Assert.IsType<WorkflowApiTimeoutException>(error.InnerException);
		Assert.Equal(_longTimeout, timeout.Limit);
	}

	[Fact]
	public async Task ARequestThatIsNotMarked_WaitsForTheStandardTimeout_WhateverTheLongOneIs()
	{
		ManualTimeProvider clock = new();
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, clock) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = JsonRequest();

		Task<HttpResponseMessage> call = invoker.SendAsync(request, TestContext.Current.CancellationToken);
		await api.Started.ConfigureAwait(true);
		clock.Advance(_timeout);

		HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => call).ConfigureAwait(true);

		Assert.Equal(_timeout, Assert.IsType<WorkflowApiTimeoutException>(error.InnerException).Limit);
	}

	[Fact]
	public async Task TheMarker_IsRemovedBeforeTheRequestLeaves_WhateverTheRequestIs()
	{
		// It belongs to the clients: neither the API nor a proxy in front of it ever sees it, and nothing else about the request changes.
		ManualTimeProvider clock = new();
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, clock) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = JsonRequest(markedLong: true);
		using HttpResponseMessage answer = new(HttpStatusCode.OK);

		Task<HttpResponseMessage> call = invoker.SendAsync(request, TestContext.Current.CancellationToken);
		await api.Started.ConfigureAwait(true);
		api.Respond(answer);
		using HttpResponseMessage response = await call.ConfigureAwait(true);

		Assert.DoesNotContain("X-GoldBull-Request-Timeout", api.LastHeaderNames);
		Assert.Contains("application/json", api.LastAccept);
		Assert.False(request.Headers.Contains("X-GoldBull-Request-Timeout"));
	}

	[Theory]
	[InlineData("long")]
	[InlineData("LONG")]
	[InlineData("short")]
	[InlineData("")]
	public async Task AnyValueOfTheMarker_IsRemoved_ButOnlyLongMakesTheLongLimit(string value)
	{
		ManualTimeProvider clock = new();
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, clock) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = JsonRequest();
		Assert.True(request.Headers.TryAddWithoutValidation("X-GoldBull-Request-Timeout", value));

		Task<HttpResponseMessage> call = invoker.SendAsync(request, TestContext.Current.CancellationToken);
		await api.Started.ConfigureAwait(true);
		Assert.DoesNotContain("X-GoldBull-Request-Timeout", api.LastHeaderNames);

		clock.Advance(_timeout);

		if (string.Equals(value, "long", StringComparison.OrdinalIgnoreCase))
		{
			Assert.False(call.IsCompleted);
			clock.Advance(_longTimeout);
		}

		HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => call).ConfigureAwait(true);

		Assert.IsType<WorkflowApiTimeoutException>(error.InnerException);
	}

	[Fact]
	public async Task ARequestForAnEventStream_HasTheMarkerRemovedToo_AndIsStillUntouched()
	{
		ManualTimeProvider clock = new();
		using ControlledHandler api = new();
		using WorkflowApiTimeoutHandler handler = new(_timeout, _longTimeout, clock) { InnerHandler = api };
		using HttpMessageInvoker invoker = new(handler);
		using HttpRequestMessage request = new(HttpMethod.Get, "https://workflow.test/v1/api/default/workflows/order-1/events");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
		Assert.True(request.Headers.TryAddWithoutValidation("X-GoldBull-Request-Timeout", "long"));
		using HttpResponseMessage stream = new(HttpStatusCode.OK);

		Task<HttpResponseMessage> call = invoker.SendAsync(request, TestContext.Current.CancellationToken);
		await api.Started.ConfigureAwait(true);

		Assert.DoesNotContain("X-GoldBull-Request-Timeout", api.LastHeaderNames);
		Assert.Equal(0, clock.PendingTimers);

		api.Respond(stream);
		using HttpResponseMessage response = await call.ConfigureAwait(true);

		Assert.Same(stream, response);
	}

	[Theory]
	[InlineData(0.0)]
	[InlineData(-1.0)]
	[InlineData(3_600_001_000.0)]
	public void ALongTimeoutOutsideTheAcceptedRange_IsRefused(double milliseconds)
		=> Assert.Throws<ArgumentOutOfRangeException>(() => new WorkflowApiTimeoutHandler(_timeout, TimeSpan.FromMilliseconds(milliseconds)));

	[Fact]
	public void ALongTimeoutAtTheMaximum_IsAccepted()
	{
		using WorkflowApiTimeoutHandler handler = new(_timeout, WorkflowApiClientOptions.MaximumLongRequestTimeout);

		Assert.NotNull(handler);
	}

	[Theory]
	[InlineData(0.0)]
	[InlineData(-1.0)]
	[InlineData(-1000.0)]
	[InlineData(600_001.0)]
	public void ATimeoutOutsideTheAcceptedRange_IsRefused(double milliseconds)
		=> Assert.Throws<ArgumentOutOfRangeException>(() => new WorkflowApiTimeoutHandler(TimeSpan.FromMilliseconds(milliseconds), _longTimeout));

	[Fact]
	public void ATimeoutThatIsInfinite_IsRefused()
		=> Assert.Throws<ArgumentOutOfRangeException>(() => new WorkflowApiTimeoutHandler(Timeout.InfiniteTimeSpan, _longTimeout));

	[Theory]
	[InlineData(1.0)]
	[InlineData(30_000.0)]
	[InlineData(600_000.0)]
	public void ATimeoutInsideTheAcceptedRange_IsAccepted(double milliseconds)
	{
		using WorkflowApiTimeoutHandler handler = new(TimeSpan.FromMilliseconds(milliseconds), _longTimeout);

		Assert.NotNull(handler);
	}

	private static HttpRequestMessage JsonRequest(bool markedLong = false)
	{
		HttpRequestMessage request = new(HttpMethod.Get, "https://workflow.test/v1/api/hubs");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

		if (markedLong)
		{
			Assert.True(request.Headers.TryAddWithoutValidation("X-GoldBull-Request-Timeout", "long"));
		}

		return request;
	}

	/// <summary>Stands for the API: it answers when told to, and until then neither answers nor fails.</summary>
	private sealed class ControlledHandler : HttpMessageHandler
	{
		private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource<HttpResponseMessage> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>Gets a task that completes when a request has reached the handler.</summary>
		public Task Started => _started.Task;

		/// <summary>Gets the token that the last request was sent with.</summary>
		public CancellationToken LastToken { get; private set; }

		/// <summary>Gets the names of the headers that the last request carried when it reached the handler.</summary>
		public IReadOnlySet<string> LastHeaderNames { get; private set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		/// <summary>Gets the media types the last request accepted when it reached the handler.</summary>
		public IReadOnlyList<string?> LastAccept { get; private set; } = [];

		/// <summary>Answers the request that waits.</summary>
		/// <param name="answer">The response to give.</param>
		public void Respond(HttpResponseMessage answer) => _answer.TrySetResult(answer);

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			LastToken = cancellationToken;
			LastHeaderNames = new HashSet<string>(request.Headers.Select(static header => header.Key), StringComparer.OrdinalIgnoreCase);
			LastAccept = [.. request.Headers.Accept.Select(static accept => accept.MediaType)];
			_started.TrySetResult();

			using CancellationTokenRegistration registration = cancellationToken.Register(() => _answer.TrySetCanceled(cancellationToken));

			return await _answer.Task.ConfigureAwait(false);
		}
	}

	/// <summary>Stands for an API that fails the way its transport does.</summary>
	/// <param name="failure">What every request throws.</param>
	private sealed class ThrowingHandler(Exception failure) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromException<HttpResponseMessage>(failure);
	}
}
