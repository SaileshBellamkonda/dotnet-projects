// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text.Json.Serialization.Metadata;

using GoldBull.Workflow.Api;
using GoldBull.Workflow.Limits;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves that the limit, priority and fairness key of a step reach the store behind a store plane or are refused, and
/// that the host of the plane admits waiting steps itself. The real endpoints are hosted in process, over the in-memory
/// store where the step has to be queued, and the real <see cref="HttpWorkflowStore"/> is bound to them.
/// </summary>
/// <remarks>
/// The expectations come from <see cref="IWorkflowMessageTransport.SupportsStepLimits"/> and
/// <see cref="WorkflowOutboundMessage"/>: what a store cannot honor fails as a configuration error and nothing is queued.
/// </remarks>
[Collection(nameof(HttpStoreInProcessHostCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
	Justification = "The HttpClient is owned by the HttpWorkflowStore it is given to, which the analyzer does not follow.")]
public sealed class HttpWorkflowStoreLimitTests
{
	private const string HUB = "default";
	private const string INSTANCE = "instance-1";
	private const string CHECKPOINT_ROUTE = "/v1/api/default/store/checkpoint";
	private const string LIMIT_CHECKPOINT_ROUTE = "/v1/api/default/store/checkpoint/limits";
	private const string LIMIT_SEND_ROUTE = "/v1/api/default/store/send-messages/limits";

	private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

	[Fact]
	public async Task ACheckpoint_WithLimitPriorityAndKey_QueuesTheStepWithThemOnTheServer()
	{
		await using ServiceProvider backing = BuildInMemoryStore(out IWorkflowStore served);
		IWorkflowLimitStore limits = (IWorkflowLimitStore)served;
		await limits.SetLimitAsync(new WorkflowLimitDefinition { Name = "api", MaxConcurrent = 1 }, cancellationToken: Cancellation).ConfigureAwait(true);

		using StoreHost host = new(served);
		WorkflowClaim claim = await CreateAndClaimAsync(host.Store).ConfigureAwait(true);

		await host.Store.CheckpointWorkflowAsync(
			Checkpoint(claim, Step("plain"), Step("limited") with { Limit = new WorkflowStepLimit("api", "k"), Priority = WorkflowStepPriority.High, FairnessKey = "tenant-a" }),
			Cancellation).ConfigureAwait(true);

		Assert.True(((IWorkflowStore)host.Store).SupportsStepLimits);
		Assert.Contains($"POST {LIMIT_CHECKPOINT_ROUTE}", host.Requests);
		WorkflowLimitUsage usage = Assert.Single(await limits.GetLimitUsageAsync(cancellationToken: Cancellation).ConfigureAwait(true));
		Assert.Equal(("api", "k", 1), (usage.Name, usage.Key, usage.Running));
		Assert.Contains(await limits.GetFairnessUsageAsync(Cancellation).ConfigureAwait(true), static key => key.Key == "tenant-a");

		// Queued after the plain step and claimed before it, so the server kept the level.
		StepClaim? first = await host.Store.TryClaimStepAsync(TimeSpan.Zero, Cancellation).ConfigureAwait(true);
		Assert.Equal("limited", first?.Payload);
	}

	[Theory]
	[InlineData("limit")]
	[InlineData("priority")]
	[InlineData("key")]
	public async Task AnyOneField_TakesTheLimitRoutes(string field)
	{
		RecordingLimitStore served = new() { SupportsStepLimits = true };
		using StoreHost host = new(served);
		WorkflowOutboundMessage step = StepWith(field);

		await host.Store.CheckpointWorkflowAsync(Checkpoint(step), Cancellation).ConfigureAwait(true);
		await host.Store.SendMessagesAsync([step], Cancellation).ConfigureAwait(true);

		Assert.Equal([$"POST {LIMIT_CHECKPOINT_ROUTE}", $"POST {LIMIT_SEND_ROUTE}"], host.Requests);
		Assert.Equal(step, Assert.Single(served.LastCheckpoint!.StepMessages));
		Assert.Equal(step, Assert.Single(served.LastSentMessages!));
	}

	[Fact]
	public async Task WithoutTheFields_TheExistingRoutesAreUsed()
	{
		RecordingLimitStore served = new();
		using StoreHost host = new(served);

		await host.Store.CheckpointWorkflowAsync(Checkpoint(Step("plain")), Cancellation).ConfigureAwait(true);
		await host.Store.SendMessagesAsync([Step("plain")], Cancellation).ConfigureAwait(true);

		Assert.Equal([$"POST {CHECKPOINT_ROUTE}", "POST /v1/api/default/store/send-messages"], host.Requests);
	}

	[Theory]
	[InlineData("limit")]
	[InlineData("priority")]
	[InlineData("key")]
	public async Task AServerWithoutTheRoutes_FailsAsAConfigurationError_AndQueuesNothing(string field)
	{
		await using ServiceProvider backing = BuildInMemoryStore(out IWorkflowStore served);
		using StoreHost host = new(served, serverPredatesLimits: true);
		WorkflowClaim claim = await CreateAndClaimAsync(host.Store).ConfigureAwait(true);

		await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(
			() => host.Store.CheckpointWorkflowAsync(Checkpoint(claim, StepWith(field)), Cancellation)).ConfigureAwait(true);
		await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(
			() => host.Store.SendMessagesAsync([StepWith(field)], Cancellation)).ConfigureAwait(true);

		Assert.Null(await served.TryClaimStepAsync(TimeSpan.Zero, Cancellation).ConfigureAwait(true));
	}

	[Fact]
	public async Task AServerStoreWithoutLimits_IsAnswered501_AndIsGivenNothing()
	{
		RecordingLimitStore served = new();
		using StoreHost host = new(served);

		WorkflowStoreConfigurationException checkpoint = await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(
			() => host.Store.CheckpointWorkflowAsync(Checkpoint(StepWith("key")), Cancellation)).ConfigureAwait(true);
		WorkflowStoreConfigurationException send = await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(
			() => host.Store.SendMessagesAsync([StepWith("key")], Cancellation)).ConfigureAwait(true);

		Assert.Equal(nameof(HttpStatusCode.NotImplemented), checkpoint.ProviderErrorCode);
		Assert.Equal(nameof(HttpStatusCode.NotImplemented), send.ProviderErrorCode);
		Assert.Null(served.LastCheckpoint);
		Assert.Null(served.LastSentMessages);
	}

	[Fact]
	public async Task ALostLease_OnTheLimitRoute_IsStillALostLease()
	{
		RecordingLimitStore served = new() { SupportsStepLimits = true, StoreLeaseException = new LeaseLostException("reassigned") };
		using StoreHost host = new(served);

		await Assert.ThrowsAsync<LeaseLostException>(
			() => host.Store.CheckpointWorkflowAsync(Checkpoint(StepWith("key")), Cancellation)).ConfigureAwait(true);
	}

	[Fact]
	public async Task TheLimitSendRoute_RefusesAnApprovalResult_AsThePlainRouteDoes()
	{
		RecordingLimitStore served = new() { SupportsStepLimits = true };
		using StoreHost host = new(served);
		ApprovalResolvedRecord decision = new() { EventId = -1, TaskScheduledId = 3, ApprovalId = "approval-1", Decision = ApprovalDecision.Approve };
		WorkflowMessage message = new() { Event = decision, Instance = new WorkflowInstanceId { InstanceId = INSTANCE, ExecutionId = "execution-1" } };

		WorkflowStoreException refusal = await Assert.ThrowsAsync<WorkflowStoreException>(
			() => host.Store.SendMessagesAsync([Step(JsonPayloadSerializer.Default.Serialize(message)!) with { FairnessKey = "tenant-a" }], Cancellation)).ConfigureAwait(true);

		Assert.Equal(nameof(HttpStatusCode.BadRequest), refusal.ProviderErrorCode);
		Assert.Null(served.LastSentMessages);
	}

	// The fake implements no approval facet, so applying the rest of such a checkpoint would drop the approvals.
	[Fact]
	public async Task ApprovalsOnTheLimitRoute_NeedTheApprovalFacet()
	{
		RecordingLimitStore served = new() { SupportsStepLimits = true };
		using StoreHost host = new(served);
		WorkflowStoreCheckpoint checkpoint = Checkpoint(StepWith("key")) with { Approvals = new WorkflowStoreApprovalChanges { Opened = [], Closed = [] } };

		await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(
			() => host.Store.CheckpointWorkflowAsync(checkpoint, Cancellation)).ConfigureAwait(true);

		Assert.Null(served.LastCheckpoint);
	}

	[Theory]
	[InlineData(true, 1)]
	[InlineData(false, 0)]
	public async Task AHostOfTheStorePlane_AdmitsWaitingStepsItself(bool enableStore, int backstops)
	{
		AdmittingStore served = new();
		BackstopClock clock = new();
		using StoreHost host = new(served, enableStore: enableStore, clock: clock);

		Assert.Equal(backstops, clock.Timers.Count);
		if (enableStore)
		{
			(TimeSpan period, TimerCallback tick, object? state) = Assert.Single(clock.Timers);
			Assert.Equal(TimeSpan.FromSeconds(30), period);
			Assert.False(served.Admitted.IsCompleted);

			tick(state);

			await served.Admitted.WaitAsync(Cancellation).ConfigureAwait(true);
		}
	}

	private static ServiceProvider BuildInMemoryStore(out IWorkflowStore store)
	{
		ServiceCollection services = new();
		services.AddInMemoryWorkflowStore(options => options.HubName = HUB);
		ServiceProvider provider = services.BuildServiceProvider();
		store = provider.GetRequiredService<IWorkflowStore>();
		return provider;
	}

	private static WorkflowOutboundMessage Step(string payload) => new() { TargetInstanceId = INSTANCE, Payload = payload };

	private static WorkflowOutboundMessage StepWith(string field) => field switch
	{
		"limit" => Step("step") with { Limit = new WorkflowStepLimit("api") },
		"priority" => Step("step") with { Priority = WorkflowStepPriority.Low },
		_ => Step("step") with { FairnessKey = "tenant-a" },
	};

	private static async Task<WorkflowClaim> CreateAndClaimAsync(HttpWorkflowStore store)
	{
		await store.CreateWorkflowAsync(
			new CreateWorkflowRequest
			{
				InstanceId = INSTANCE,
				ExecutionId = "execution-1",
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = "Test",
				Version = "V1",
				StartMessagePayload = "{}",
				DedupeStatuses = [],
			},
			Cancellation).ConfigureAwait(false);

		WorkflowClaim? claim = await store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, Cancellation).ConfigureAwait(false);
		return Assert.IsType<WorkflowClaim>(claim);
	}

	private static WorkflowStoreCheckpoint Checkpoint(params WorkflowOutboundMessage[] steps)
		=> Checkpoint(
			new WorkflowClaim
			{
				InstanceId = INSTANCE,
				ExecutionId = "execution-1",
				ExecutionCreatedAt = DateTime.UtcNow,
				LockToken = "token-1",
				LockedUntil = DateTime.UtcNow,
				Messages = [],
			},
			steps);

	private static WorkflowStoreCheckpoint Checkpoint(WorkflowClaim claim, params WorkflowOutboundMessage[] steps) => new()
	{
		InstanceId = claim.InstanceId,
		ExecutionId = claim.ExecutionId,
		ExecutionCreatedAt = claim.ExecutionCreatedAt,
		LockToken = claim.LockToken,
		NewHistoryEvents = [],
		ConsumedMessageIds = [],
		WorkflowMessages = [],
		TimerMessages = [],
		StepMessages = steps,
		State = new WorkflowSnapshot
		{
			Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId },
			Name = "Test",
			Version = "V1",
			Status = WorkflowStatus.Running,
			CreatedTime = claim.ExecutionCreatedAt,
			LastUpdatedTime = claim.ExecutionCreatedAt,
		},
	};

	// The API host with its store replaced, and an HTTP store bound to it.
	private sealed class StoreHost : IDisposable
	{
		private readonly WorkflowApiFactory _factory;
		private readonly WebApplicationFactory<Program> _host;

		public StoreHost(IWorkflowStore served, bool serverPredatesLimits = false, bool enableStore = true, TimeProvider? clock = null)
		{
			Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings(HUB);
			settings["WorkflowApi:EnableStore"] = enableStore ? "true" : "false";
			_factory = new WorkflowApiFactory(settings);
			_host = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
			{
				services.AddKeyedSingleton(HUB, (_, _) => served);
				if (clock is not null)
				{
					services.Replace(ServiceDescriptor.Singleton(clock));
				}
			}));

			// The client is built as AddHttpWorkflowStore builds it.
			RefitSettings refitSettings = new()
			{
				ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions
				{
					TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
					PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
					DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
					PropertyNameCaseInsensitive = true,
					Converters = { new JsonStringEnumConverter() },
				}),
			};
			HttpClient http = new(new Plane(Requests, serverPredatesLimits) { InnerHandler = _host.Server.CreateHandler() })
			{
				BaseAddress = _host.Server.BaseAddress,
			};
			Store = new HttpWorkflowStore(RestService.ForGenerated<IWorkflowStoreApiClient>(http, refitSettings), http, HUB, http.Timeout);
		}

		public HttpWorkflowStore Store { get; }

		// The writes of checkpoints and messages, in order.
		public List<string> Requests { get; } = [];

		public void Dispose()
		{
			Store.Dispose();
			_host.Dispose();
			_factory.Dispose();
		}
	}

	// Notes the writes, and can answer for a server that has none of the limit routes.
	private sealed class Plane(List<string> requests, bool predatesLimits) : DelegatingHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			string path = request.RequestUri!.AbsolutePath;
			if (path.Contains("/store/checkpoint", StringComparison.Ordinal) || path.Contains("/store/send-messages", StringComparison.Ordinal))
			{
				requests.Add($"{request.Method} {path}");
			}

			return predatesLimits && path.EndsWith("/limits", StringComparison.Ordinal)
				? Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request })
				: base.SendAsync(request, cancellationToken);
		}
	}

	// SupportsStepLimits is what the server's routes ask of its store.
	private sealed class RecordingLimitStore : FakeWorkflowStore, IWorkflowStore
	{
		public bool SupportsStepLimits { get; init; }
	}

	// Only the two members the backstop calls are served.
	private sealed class AdmittingStore : FakeWorkflowStore, IWorkflowLimitStore
	{
		private readonly TaskCompletionSource _admitted = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Admitted => _admitted.Task;

		public Task<int> AdmitWaitingStepsAsync(CancellationToken cancellationToken = default)
		{
			_admitted.TrySetResult();
			return Task.FromResult(0);
		}

		public Task<IReadOnlyList<WorkflowLimitUsage>> GetLimitUsageAsync(string? name = null, CancellationToken cancellationToken = default)
			=> Task.FromResult<IReadOnlyList<WorkflowLimitUsage>>([]);

		public Task<bool> SetLimitAsync(WorkflowLimitDefinition definition, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<bool> DeleteLimitAsync(string name, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowLimitDefinition>> ListLimitsAsync(CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<WorkflowFairnessSettings> GetFairnessSettingsAsync(CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<bool> SetFairnessSettingsAsync(WorkflowFairnessSettings settings, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<WorkflowFairnessKey?> GetFairnessKeyAsync(string key, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<bool> SetFairnessKeyAsync(WorkflowFairnessKey configuration, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<bool> DeleteFairnessKeyAsync(string key, CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowFairnessUsage>> GetFairnessUsageAsync(CancellationToken cancellationToken = default)
			=> throw new NotSupportedException();
	}

	// Keeps the timers of the backstop's interval and fires none by itself; every other timer runs as usual.
	private sealed class BackstopClock : TimeProvider
	{
		private readonly ConcurrentQueue<(TimeSpan Period, TimerCallback Tick, object? State)> _timers = new();

		public ConcurrentQueue<(TimeSpan Period, TimerCallback Tick, object? State)> Timers => _timers;

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			if (period != WorkflowLimitConstants.BackstopInterval)
			{
				return base.CreateTimer(callback, state, dueTime, period);
			}

			_timers.Enqueue((period, callback, state));
			return base.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		}
	}
}
