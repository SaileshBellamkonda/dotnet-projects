// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Table-driven proof of <see cref="HttpWorkflowStore"/>'s HTTP-status-to-exception translation, against a hand
/// written fake <see cref="IWorkflowStoreApiClient"/> — no live server needed, since the translation logic itself
/// never touches the network. Mirrors how <c>PostgreSqlWorkflowStateStore.Spi.cs</c>'s SQLSTATE mapping is a pure,
/// server-independent function too.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
	Justification = "Ownership of the HttpClient/HttpResponseMessage transfers into HttpWorkflowStore/ApiResponse<T> respectively, neither of which the analyzer traces through a constructor call - the same known gap WorkflowStoreHttpServiceCollectionExtensions.CreateStore documents. Every instance here is process-local and short-lived for the duration of one test.")]
public sealed class HttpWorkflowStoreExceptionTranslationTests
{
	[Theory]
	[InlineData(HttpStatusCode.NotFound, typeof(HubNotFoundException))]
	[InlineData(HttpStatusCode.InternalServerError, typeof(TransientWorkflowStoreException))]
	[InlineData(HttpStatusCode.ServiceUnavailable, typeof(TransientWorkflowStoreException))]
	[InlineData(HttpStatusCode.BadRequest, typeof(WorkflowStoreException))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonWorkflow_ANonSuccessStatus_TranslatesToTheGenericFailureFamily(HttpStatusCode statusCode, Type expectedExceptionType)
	{
		FakeWorkflowStoreApiClient client = new() { StringResponse = BuildResponse<string>(statusCode) };
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));

		WorkflowStoreException exception = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => store.AbandonWorkflowAsync("instance-1", "token-1", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.IsType(expectedExceptionType, exception);
	}

	[Theory]
	[InlineData(HttpStatusCode.Conflict, typeof(LeaseLostException))]
	[InlineData(HttpStatusCode.NotFound, typeof(HubNotFoundException))]
	[InlineData(HttpStatusCode.InternalServerError, typeof(TransientWorkflowStoreException))]
	[InlineData(HttpStatusCode.ServiceUnavailable, typeof(TransientWorkflowStoreException))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflow_ANonSuccessStatus_TranslatesLeaseFailuresDistinctly(HttpStatusCode statusCode, Type expectedExceptionType)
	{
		FakeWorkflowStoreApiClient client = new() { CheckpointResponse = BuildResponse<string>(statusCode) };
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));

		WorkflowStoreException exception = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => store.CheckpointWorkflowAsync(BuildCheckpoint(approvals: null), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.IsType(expectedExceptionType, exception);
	}

	// A 404 is what a server predating approvals answers: it must not read as a lost lease, nor poison the workflow.
	[Theory]
	[InlineData(HttpStatusCode.Conflict, typeof(LeaseLostException))]
	[InlineData(HttpStatusCode.NotFound, typeof(WorkflowStoreConfigurationException))]
	[InlineData(HttpStatusCode.NotImplemented, typeof(WorkflowStoreConfigurationException))]
	[InlineData(HttpStatusCode.BadRequest, typeof(WorkflowStoreException))]
	[InlineData(HttpStatusCode.InternalServerError, typeof(TransientWorkflowStoreException))]
	[InlineData(HttpStatusCode.ServiceUnavailable, typeof(TransientWorkflowStoreException))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflow_CarryingApprovals_TakesTheApprovalRoute_AndTranslatesItsFailures(HttpStatusCode statusCode, Type expectedExceptionType)
	{
		// The plain route's response is left unset, so a checkpoint sent there would not fail this way.
		FakeWorkflowStoreApiClient client = new() { ApprovalCheckpointResponse = BuildResponse<string>(statusCode) };
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));
		WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(new WorkflowStoreApprovalChanges { Opened = [], Closed = ["approval-1"] });

		WorkflowStoreException exception = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => store.CheckpointWorkflowAsync(checkpoint, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.IsType(expectedExceptionType, exception);
	}

	// A 404 is what a server predating running again answers; its plain send route would have queued the request and
	// never delivered it.
	[Theory]
	[InlineData(HttpStatusCode.NotFound, typeof(WorkflowStoreConfigurationException))]
	[InlineData(HttpStatusCode.NotImplemented, typeof(WorkflowStoreConfigurationException))]
	[InlineData(HttpStatusCode.BadRequest, typeof(WorkflowStoreException))]
	[InlineData(HttpStatusCode.InternalServerError, typeof(TransientWorkflowStoreException))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_AskingToRunAgain_TakesTheRerunRoute_AndTranslatesItsFailures(HttpStatusCode statusCode, Type expectedExceptionType)
	{
		// The plain route is not implemented by the fake, so a request sent there would not fail this way.
		FakeWorkflowStoreApiClient client = new() { RerunSendResponse = BuildResponse<string>(statusCode) };
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));

		WorkflowStoreException exception = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => store.SendMessagesAsync(
				[new WorkflowOutboundMessage { TargetInstanceId = "instance-1", Payload = "{}", RevivesForRerun = true }],
				TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.IsType(expectedExceptionType, exception);
	}

	[Theory]
	[InlineData(HttpStatusCode.Conflict, typeof(LeaseLostException))]
	[InlineData(HttpStatusCode.NotFound, typeof(WorkflowStoreConfigurationException))]
	[InlineData(HttpStatusCode.NotImplemented, typeof(WorkflowStoreConfigurationException))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AcknowledgeApprovalNotice_ANonSuccessStatus_TranslatesStaleLeasesDistinctly(HttpStatusCode statusCode, Type expectedExceptionType)
	{
		FakeWorkflowStoreApiClient client = new() { StringResponse = BuildResponse<string>(statusCode) };
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));

		WorkflowStoreException exception = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => store.AcknowledgeApprovalNoticeAsync("notice-1", "token-1", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.IsType(expectedExceptionType, exception);
	}

	// A 404 is what a server predating the route answers, and a 501 one whose store cannot read its queue.
	[Theory]
	[InlineData(HttpStatusCode.NotFound)]
	[InlineData(HttpStatusCode.NotImplemented)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStepQueue_FromAServerThatCannotReadIt_IsUnknownRatherThanAFailure(HttpStatusCode statusCode)
	{
		FakeWorkflowStoreApiClient client = new() { StepQueueResponse = BuildResponse<IReadOnlyList<WorkflowStepQueueEntry>>(statusCode) };
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));

		Assert.Null(await store.GetStepQueueAsync("instance-1", TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(HttpStatusCode.BadRequest, typeof(WorkflowStoreException))]
	[InlineData(HttpStatusCode.ServiceUnavailable, typeof(TransientWorkflowStoreException))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStepQueue_AnyOtherFailure_TranslatesToTheGenericFailureFamily(HttpStatusCode statusCode, Type expectedExceptionType)
	{
		FakeWorkflowStoreApiClient client = new() { StepQueueResponse = BuildResponse<IReadOnlyList<WorkflowStepQueueEntry>>(statusCode) };
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));

		WorkflowStoreException exception = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => store.GetStepQueueAsync("instance-1", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.IsType(expectedExceptionType, exception);
	}

	// A worker captures logs unless told not to, so a server that cannot keep them must not be sent every batch.
	[Theory]
	[InlineData(HttpStatusCode.NotFound)]
	[InlineData(HttpStatusCode.NotImplemented)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AppendLogs_ToAServerThatCannotKeepThem_IsDroppedUnsentForAWhile(HttpStatusCode statusCode)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SteppedTimeProvider time = new();
		FakeWorkflowStoreApiClient client = new() { StringResponse = BuildResponse<string>(statusCode) };
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5)) { TimeProvider = time };
		WorkflowLogAppendRequest request = new() { InstanceId = "instance-1", ExecutionId = "execution-1", Entries = [] };

		await store.AppendLogsAsync(request, ct).ConfigureAwait(true);
		time.Advance(TimeSpan.FromMinutes(4));
		await store.AppendLogsAsync(request, ct).ConfigureAwait(true);

		Assert.Equal(1, client.LogAppendCount);

		// The server was upgraded meanwhile: it is asked again, and from then on sent everything.
		time.Advance(TimeSpan.FromMinutes(1));
		client.StringResponse = BuildResponse<string>(HttpStatusCode.NoContent);
		await store.AppendLogsAsync(request, ct).ConfigureAwait(true);
		await store.AppendLogsAsync(request, ct).ConfigureAwait(true);

		Assert.Equal(3, client.LogAppendCount);
	}

	// A 404 is what a server predating the worker registry answers, and a 501 one whose store lacks it.
	[Theory]
	[InlineData(HttpStatusCode.NotFound)]
	[InlineData(HttpStatusCode.NotImplemented)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkerRegistry_OfAServerThatCannotKeepOne_DoesNothingAndKnowsNothing(HttpStatusCode statusCode)
	{
		FakeWorkflowStoreApiClient client = new()
		{
			StringResponse = BuildResponse<string>(statusCode),
			HeartbeatResponse = BuildResponse<WorkerHeartbeatResponse>(statusCode),
			WorkerListResponse = BuildResponse<IReadOnlyList<WorkflowWorkerInfo>>(statusCode),
		};
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));
		CancellationToken ct = TestContext.Current.CancellationToken;

		await store.RegisterWorkerAsync(new WorkflowWorkerRegistration { WorkerId = "worker", HeartbeatInterval = TimeSpan.FromSeconds(30) }, ct).ConfigureAwait(true);
		await store.RemoveWorkerAsync("worker", ct).ConfigureAwait(true);

		Assert.False(await store.HeartbeatWorkerAsync("worker", ct).ConfigureAwait(true));
		Assert.Null(await store.ListWorkersAsync(ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(HttpStatusCode.BadRequest, typeof(WorkflowStoreException))]
	[InlineData(HttpStatusCode.ServiceUnavailable, typeof(TransientWorkflowStoreException))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkerRegistry_AnyOtherFailure_TranslatesToTheGenericFailureFamily(HttpStatusCode statusCode, Type expectedExceptionType)
	{
		FakeWorkflowStoreApiClient client = new() { HeartbeatResponse = BuildResponse<WorkerHeartbeatResponse>(statusCode) };
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));

		WorkflowStoreException exception = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => store.HeartbeatWorkerAsync("worker", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.IsType(expectedExceptionType, exception);
	}

	[Theory]
	[InlineData(HttpStatusCode.Conflict, typeof(WorkflowInstanceAlreadyExistsException))]
	[InlineData(HttpStatusCode.BadRequest, typeof(InvalidDedupeStatusException))]
	[InlineData(HttpStatusCode.NotFound, typeof(HubNotFoundException))]
	[InlineData(HttpStatusCode.InternalServerError, typeof(TransientWorkflowStoreException))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflow_ANonSuccessStatus_TranslatesAlreadyExistsDistinctly(HttpStatusCode statusCode, Type expectedExceptionType)
	{
		FakeWorkflowStoreApiClient client = new() { CreateWorkflowResponse = BuildResponse<string>(statusCode) };
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));
		CreateWorkflowRequest request = new()
		{
			InstanceId = "instance-1",
			ExecutionId = "execution-1",
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "Test",
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = [],
		};

		WorkflowStoreException exception = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => store.CreateWorkflowAsync(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.IsType(expectedExceptionType, exception);
	}

	[Theory]
	[InlineData("""{"type":"urn:goldbull:workflow:continuation-token-mismatch","status":400}""", typeof(ContinuationTokenMismatchException))]
	[InlineData("""{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","status":400}""", typeof(WorkflowStoreException))]
	[InlineData("<html>Bad Request</html>", typeof(WorkflowStoreException))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Query_ABadRequest_IsATokenMismatchOnlyForThatProblemType(string body, Type expectedExceptionType)
	{
		using HttpRequestMessage request = new(HttpMethod.Post, new Uri("http://store.test/v1/api/default/store/query"));
		using HttpResponseMessage response = new(HttpStatusCode.BadRequest)
		{
			RequestMessage = request,
			Content = new StringContent(body, Encoding.UTF8, "application/json"),
		};
		RefitSettings settings = new();
		ApiException error = await ApiException.Create(request, HttpMethod.Post, response, settings).ConfigureAwait(true);
		FakeWorkflowStoreApiClient client = new() { QueryResponse = new ApiResponse<WorkflowQueryResult>(response, null!, settings, error) };
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));

		WorkflowStoreException exception = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => store.QueryAsync(new WorkflowQuery(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.IsType(expectedExceptionType, exception);
	}

	// A bare 404 on these routes also means a server that has no such route, which is not an error for the logs and the
	// registry and a configuration failure for running again. The problem type tells a deleted hub apart.
	[Theory]
	[InlineData("logs")]
	[InlineData("register")]
	[InlineData("rerun")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task A404OfTheHubNotFoundProblemType_IsADeletedHub(string call)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using HttpRequestMessage request = new(HttpMethod.Post, new Uri("http://store.test/v1/api/default/store/logs"));
		using HttpResponseMessage response = new(HttpStatusCode.NotFound)
		{
			RequestMessage = request,
			Content = new StringContent("""{"type":"urn:goldbull:workflow:hub-not-found","status":404}""", Encoding.UTF8, "application/problem+json"),
		};
		RefitSettings settings = new();
		ApiException error = await ApiException.Create(request, HttpMethod.Post, response, settings).ConfigureAwait(true);
		ApiResponse<string> refused = new(response, null!, settings, error);
		FakeWorkflowStoreApiClient client = new() { StringResponse = refused, RerunSendResponse = refused };
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));

		await Assert.ThrowsAsync<HubNotFoundException>(() => call switch
		{
			"logs" => store.AppendLogsAsync(new WorkflowLogAppendRequest { InstanceId = "instance-1", ExecutionId = "execution-1", Entries = [] }, ct),
			"register" => store.RegisterWorkerAsync(new WorkflowWorkerRegistration { WorkerId = "worker", HeartbeatInterval = TimeSpan.FromSeconds(30) }, ct),
			_ => store.SendMessagesAsync([new WorkflowOutboundMessage { TargetInstanceId = "instance-1", Payload = "{}", RevivesForRerun = true }], ct),
		}).ConfigureAwait(true);
	}

	private static WorkflowStoreCheckpoint BuildCheckpoint(WorkflowStoreApprovalChanges? approvals) => new()
	{
		InstanceId = "instance-1",
		ExecutionId = "execution-1",
		ExecutionCreatedAt = DateTime.UtcNow,
		LockToken = "token-1",
		NewHistoryEvents = [],
		ConsumedMessageIds = [],
		WorkflowMessages = [],
		TimerMessages = [],
		StepMessages = [],
		Approvals = approvals,
		State = new WorkflowSnapshot
		{
			Instance = new WorkflowInstanceId { InstanceId = "instance-1", ExecutionId = "execution-1" },
			Name = "Test",
			Version = "1.0",
			Status = WorkflowStatus.Running,
			CreatedTime = DateTime.UtcNow,
			LastUpdatedTime = DateTime.UtcNow,
		},
	};

	private static ApiResponse<T> BuildResponse<T>(HttpStatusCode statusCode)
		where T : class
		=> new(new HttpResponseMessage(statusCode) { RequestMessage = new HttpRequestMessage() }, null!, new RefitSettings());

	/// <summary>A clock that moves only when told to.</summary>
	private sealed class SteppedTimeProvider : TimeProvider
	{
		private long _timestamp = 1;

		public override long TimestampFrequency => TimeSpan.TicksPerSecond;

		public override long GetTimestamp() => _timestamp;

		public void Advance(TimeSpan by) => _timestamp += by.Ticks;
	}
}
