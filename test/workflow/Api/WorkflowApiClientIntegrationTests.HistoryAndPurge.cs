// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

namespace GoldBull.Workflow.Api;

public sealed partial class WorkflowApiClientIntegrationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowHistoryAsync_ReturnsTheConfiguredEvents_OldestFirst()
	{
		FakeWorkflowStore store = new()
		{
			Snapshot = SampleSnapshot(),
			History =
			[
				new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = """{"eventType":"ExecutionStarted","eventId":-1}""" },
				new WorkflowHistoryEnvelope { SequenceNumber = 1, Payload = """{"eventType":"TimerFired","eventId":7}""" },
			],
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> response = await client
			.GetWorkflowHistoryAsync("default", "i", "e", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.NotNull(response.Content);
		Assert.Equal(2, response.Content.Count);
		Assert.Equal("ExecutionStarted", response.Content[0].EventType);
		Assert.Equal("TimerFired", response.Content[1].EventType);
		Assert.Equal(7, response.Content[1].EventId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task HistoryPageAndEventAsync_ReturnASummaryPage_ThenTheEventInFull()
	{
		FakeWorkflowStore store = new()
		{
			History =
			[
				new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = """{"eventType":"StepScheduled","eventId":0,"name":"Charge","input":"in"}""" },
				new WorkflowHistoryEnvelope { SequenceNumber = 1, Payload = """{"eventType":"TurnCompleted","eventId":-1}""" },
			],
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> page = await client
			.GetWorkflowHistoryPageAsync("default", "i", "e", pageSize: 1, summary: true, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		ApiResponse<WorkflowHistoryEventResponse> full = await client
			.GetWorkflowHistoryEventAsync("default", "i", "e", 0, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(page.IsSuccessStatusCode, (page.Error as ApiException)?.Content);
		WorkflowHistoryEventResponse summary = Assert.Single(page.Content!);
		Assert.Equal("in", summary.PayloadPreview);
		Assert.Equal(2L, summary.PayloadSize);
		Assert.Equal("0", Assert.Single(page.Headers!.GetValues("X-Next-Sequence")));

		Assert.True(full.IsSuccessStatusCode, (full.Error as ApiException)?.Content);
		Assert.Equal("in", full.Content!.Raw!.Value.GetProperty("input").GetString());
		Assert.Null(full.Content.PayloadPreview);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FailureAndParent_ReachTheSingleReadAndTheExecutions_ButNotTheList()
	{
		WorkflowSnapshot failed = SampleSnapshot() with
		{
			Status = WorkflowStatus.Failed,
			Parent = new ParentWorkflowInfo { Instance = new WorkflowInstanceId { InstanceId = "parent", ExecutionId = "parent-execution" }, TaskScheduleId = 3 },
			FailureDetails = new FailureDetails(
				"System.InvalidOperationException",
				"the order could not be charged",
				stackTrace: "at Charge()",
				innerFailure: new FailureDetails("System.TimeoutException", "the gateway did not answer"),
				isNonRetriable: true,
				properties: new Dictionary<string, string>(StringComparer.Ordinal) { ["Step"] = "Charge" },
				category: FailureCategory.CallerOrConfig),
		};
		FakeWorkflowStore store = new()
		{
			Snapshot = failed,
			Executions = [failed],
			QueryResult = new WorkflowQueryResult { Instances = [failed] },
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<WorkflowInstanceResponse> single = await client.GetWorkflowAsync("default", "i", TestContext.Current.CancellationToken).ConfigureAwait(true);
		ApiResponse<IReadOnlyList<WorkflowInstanceResponse>> executions = await client.ListWorkflowExecutionsAsync("default", "i", TestContext.Current.CancellationToken).ConfigureAwait(true);
		ApiResponse<WorkflowPageResponse> list = await client.ListWorkflowsAsync("default", cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(single.IsSuccessStatusCode, (single.Error as ApiException)?.Content);
		Assert.True(executions.IsSuccessStatusCode, (executions.Error as ApiException)?.Content);
		Assert.True(list.IsSuccessStatusCode, (list.Error as ApiException)?.Content);

		foreach (WorkflowInstanceResponse instance in new[] { single.Content!, Assert.Single(executions.Content!) })
		{
			Assert.Equal("parent", instance.ParentInstanceId);
			Assert.Equal("parent-execution", instance.ParentExecutionId);

			WorkflowFailureResponse failure = Assert.IsType<WorkflowFailureResponse>(instance.FailureDetails);
			Assert.Equal("System.InvalidOperationException", failure.ErrorType);
			Assert.Equal("the order could not be charged", failure.ErrorMessage);
			Assert.Equal("at Charge()", failure.StackTrace);
			Assert.True(failure.IsNonRetriable);
			Assert.Equal("CallerOrConfig", failure.Category);
			Assert.Equal("Charge", failure.Properties!["Step"]);

			// An unknown category is written too, although the engine's own type leaves it off the wire.
			WorkflowFailureResponse inner = Assert.IsType<WorkflowFailureResponse>(failure.InnerFailure);
			Assert.Equal("System.TimeoutException", inner.ErrorType);
			Assert.Equal("Unknown", inner.Category);
			Assert.False(inner.IsNonRetriable);
			Assert.Null(inner.InnerFailure);
		}

		WorkflowInstanceResponse row = Assert.Single(list.Content!.Instances);
		Assert.Equal("parent", row.ParentInstanceId);
		Assert.Null(row.FailureDetails);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeWorkflowsAsync_SendsEveryPartOfTheFilter()
	{
		FakeWorkflowStore store = new() { PurgeCount = 2 };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);
		DateTimeOffset from = new(2026, 1, 2, 5, 4, 5, TimeSpan.FromHours(2));
		DateTimeOffset to = from.AddDays(1);

		ApiResponse<PurgeResponse> response = await client.PurgeWorkflowsAsync(
			"default",
			new PurgeWorkflowsRequest
			{
				CreatedTimeFrom = from,
				CreatedTimeTo = to,
				CompletedTimeTo = to,
				RuntimeStatus = ["Completed", "Failed"],
				InstanceIds = ["a", "b"],
				Limit = 10,
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal(2, response.Content!.DeletedInstanceCount);

		WorkflowPurgeFilter filter = store.LastPurgeFilter!;
		Assert.Equal(from.UtcDateTime, filter.CreatedTimeFrom.ToUniversalTime());
		Assert.Equal(to.UtcDateTime, filter.CreatedTimeTo!.Value.ToUniversalTime());
		Assert.Equal(to.UtcDateTime, filter.CompletedTimeTo!.Value.ToUniversalTime());
		Assert.Equal([WorkflowStatus.Completed, WorkflowStatus.Failed], filter.RuntimeStatus);
		Assert.Equal(["a", "b"], filter.InstanceIds);
		Assert.Equal(10, filter.Limit);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeWorkflowsAsync_WithARunningStatus_IsRefused()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<PurgeResponse> response = await client.PurgeWorkflowsAsync(
			"default",
			new PurgeWorkflowsRequest { CreatedTimeFrom = DateTimeOffset.UnixEpoch, RuntimeStatus = ["Running"] },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastPurgeFilter);
	}
}
