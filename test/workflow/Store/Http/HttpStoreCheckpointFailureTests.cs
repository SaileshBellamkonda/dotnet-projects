// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization.Metadata;
using GoldBull.Workflow.Api;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves what an <see cref="HttpWorkflowStore"/> is told when the store behind a store plane fails a checkpoint: a
/// transient failure (a deadlock, a lost connection) or a misconfigured store (a missing permission or table) reaches the
/// worker as a <see cref="TransientWorkflowStoreException"/>, which the engine retries without counting it toward
/// poisoning the workflow, and a permanent failure does not. The
/// real store-plane endpoint is hosted in process over a fake store that throws, and the real client of the plane is
/// bound to it, so the status code the endpoint chooses and the exception the client builds from it are both observed.
/// </summary>
[Collection(nameof(HttpStoreInProcessHostCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
	Justification = "Ownership of the HttpClient transfers into HttpWorkflowStore, which the analyzer does not trace through a constructor call - the same known gap WorkflowStoreHttpServiceCollectionExtensions.CreateStore documents. Every instance here is process-local and short-lived for the duration of one test.")]
public sealed class HttpStoreCheckpointFailureTests
{
	[Theory]
	[InlineData("40P01")]
	[InlineData("08006")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_ATransientStoreFailure_IsAnswered503_AndReachesTheWorkerAsTransient(string providerErrorCode)
	{
		TransientWorkflowStoreException storeFailure = new("the database is down", providerErrorCode);

		CheckpointOutcome outcome = await CheckpointAgainstAFailingStoreAsync(storeFailure).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, outcome.ServerStatus);
		_ = Assert.IsType<TransientWorkflowStoreException>(outcome.WorkerFailure);
		Assert.Contains("the database is down", outcome.WorkerFailure.Message, StringComparison.Ordinal);
	}

	// The engine does not poison a workflow for a store that is misconfigured when it meets one in process, so over HTTP it
	// must reach the worker as the same kind of failure that is not counted: a transient one, not the base exception.
	[Theory]
	[InlineData("42501")]
	[InlineData("42P01")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_AMisconfiguredStore_IsAnswered503_AndReachesTheWorkerAsTransient(string providerErrorCode)
	{
		WorkflowStoreConfigurationException storeFailure = new("permission denied for table", providerErrorCode);

		CheckpointOutcome outcome = await CheckpointAgainstAFailingStoreAsync(storeFailure).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, outcome.ServerStatus);
		_ = Assert.IsType<TransientWorkflowStoreException>(outcome.WorkerFailure);
		Assert.Contains("permission denied for table", outcome.WorkerFailure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_ALostLease_IsAnswered409_AndReachesTheWorkerAsLeaseLost()
	{
		CheckpointOutcome outcome = await CheckpointAgainstAFailingStoreAsync(new LeaseLostException("reassigned")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, outcome.ServerStatus);
		_ = Assert.IsType<LeaseLostException>(outcome.WorkerFailure);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_APermanentStoreFailure_IsAnswered400_AndReachesTheWorkerAsAPlainStoreFailure()
	{
		CheckpointOutcome outcome = await CheckpointAgainstAFailingStoreAsync(new WorkflowStoreException("no such previous execution")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, outcome.ServerStatus);
		_ = Assert.IsType<WorkflowStoreException>(outcome.WorkerFailure);
	}

	/// <summary>Sends one checkpoint to a store plane whose store throws <paramref name="storeFailure"/>, directly and through an <see cref="HttpWorkflowStore"/>.</summary>
	/// <param name="storeFailure">What the store throws when it is asked to apply the checkpoint.</param>
	/// <returns>The status the endpoint answered and the exception the store client threw.</returns>
	private static async Task<CheckpointOutcome> CheckpointAgainstAFailingStoreAsync(Exception storeFailure)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		FakeWorkflowStore store = new() { StoreLeaseException = storeFailure };
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithStore(store);

		using HttpClient raw = host.CreateClient();
		using HttpResponseMessage response = await raw.PostAsJsonAsync(
			new Uri("/v1/api/default/store/checkpoint", UriKind.Relative),
			BuildCheckpoint(),
			cancellationToken).ConfigureAwait(true);

		// The client is built as AddHttpWorkflowStore builds it, bound to the in-memory test host.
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
		HttpClient storeHttp = host.CreateClient();
		IWorkflowStoreApiClient api = RestService.ForGenerated<IWorkflowStoreApiClient>(storeHttp, refitSettings);
		using HttpWorkflowStore httpStore = new(api, storeHttp, "default", storeHttp.Timeout);

		WorkflowStoreException workerFailure = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => httpStore.CheckpointWorkflowAsync(BuildCheckpoint(), cancellationToken)).ConfigureAwait(true);

		return new CheckpointOutcome(response.StatusCode, workerFailure);
	}

	private static WorkflowStoreCheckpoint BuildCheckpoint() => new()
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
		Approvals = null,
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

	/// <summary>What one checkpoint produced: the endpoint's status and the exception the store client threw.</summary>
	/// <param name="ServerStatus">The status the endpoint answered a direct request with.</param>
	/// <param name="WorkerFailure">The exception <see cref="HttpWorkflowStore"/> threw.</param>
	private sealed record CheckpointOutcome(HttpStatusCode ServerStatus, WorkflowStoreException WorkerFailure);
}
