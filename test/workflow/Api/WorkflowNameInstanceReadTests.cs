// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.RegularExpressions;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that the single-instance read and the executions read show a restricted caller only allowed names, and answer
/// for anything else exactly as for an id that does not exist.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: a hidden instance must not be told apart from a missing one,
/// so the status, the headers and the body are compared with a store that has no such instance. The store has no pattern
/// for a read by id, so the check is made on the snapshot it returns: its workflow name and, for an entity id, the
/// entity name inside the id must both be allowed. An unrestricted caller costs no extra store call.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WorkflowNameInstanceReadTests
{
	private static readonly string _entityId = EntityInstanceId.Format("Counter", "k1");

	private static string InstanceRoute(string instanceId) => $"default/workflows/{Uri.EscapeDataString(instanceId)}";

	private static WorkflowSnapshot Snapshot(string name, string instanceId = RunFixtures.INSTANCE_ID, string executionId = "e-1")
		=> RunFixtures.Snapshot(WorkflowStatus.Completed, instanceId, executionId) with { Name = name };

	[Fact]
	public async Task RestrictedCaller_AllowedInstance_IsReturned()
	{
		RecordingWorkflowStore store = new() { Snapshot = Snapshot("Order") };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Ord*"));

		using HttpResponseMessage response = await host.GetAsync(InstanceRoute(RunFixtures.INSTANCE_ID), WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Theory]
	[InlineData("Pay*")]
	[InlineData("order")]
	public async Task RestrictedCaller_DisallowedInstance_IsAnsweredExactlyAsAMissingOne(string pattern)
	{
		RecordingWorkflowStore hidden = new() { Snapshot = Snapshot("Order") };
		RecordingWorkflowStore missing = new() { Snapshot = null };
		using WorkflowNameTestHost hiddenHost = new(hidden, new FakeWorkflowNameAuthorizer(pattern));
		using WorkflowNameTestHost missingHost = new(missing, new FakeWorkflowNameAuthorizer(pattern));

		using HttpResponseMessage hiddenResponse = await hiddenHost.GetAsync(InstanceRoute(RunFixtures.INSTANCE_ID), WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);
		using HttpResponseMessage missingResponse = await missingHost.GetAsync(InstanceRoute(RunFixtures.INSTANCE_ID), WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
		await AssertSameAnswerAsync(missingResponse, hiddenResponse).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("Counter", "Order", true)]
	[InlineData("Counter", "Counter", true)]
	[InlineData("Order", "Order", false)]
	[InlineData("Counter", "Other", false)]
	public async Task RestrictedCaller_EntityInstance_NeedsTheEntityNameAndTheExecutionNameAllowed(string entityPattern, string executionName, bool expectedAllowed)
	{
		RecordingWorkflowStore store = new() { Snapshot = Snapshot(executionName, _entityId) };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(entityPattern, "Order"));

		using HttpResponseMessage response = await host.GetAsync(InstanceRoute(_entityId), WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(expectedAllowed ? HttpStatusCode.OK : HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task RestrictedCaller_EntityWhoseExecutionNameIsAllowed_ButEntityNameIsNot_IsHidden()
	{
		RecordingWorkflowStore store = new() { Snapshot = Snapshot("Order", _entityId) };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order"));

		using HttpResponseMessage response = await host.GetAsync(InstanceRoute(_entityId), WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task RestrictedCaller_EmptyList_HidesEveryInstanceAndExecution()
	{
		RecordingWorkflowStore store = new() { Snapshot = Snapshot("Order"), Executions = [Snapshot("Order")] };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer());

		using HttpResponseMessage instance = await host.GetAsync(InstanceRoute(RunFixtures.INSTANCE_ID), WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);
		using HttpResponseMessage executions = await host.GetAsync($"{InstanceRoute(RunFixtures.INSTANCE_ID)}/executions", WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, instance.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, executions.StatusCode);
	}

	[Fact]
	public async Task RestrictedCaller_Executions_ShowsOnlyTheAllowedOnes()
	{
		RecordingWorkflowStore store = new()
		{
			Executions = [Snapshot("Order", executionId: "e-1"), Snapshot("Payment", executionId: "e-2"), Snapshot("Order", executionId: "e-3")],
		};
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order"));

		using HttpResponseMessage response = await host.GetAsync($"{InstanceRoute(RunFixtures.INSTANCE_ID)}/executions", WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(2, body.RootElement.GetArrayLength());
		Assert.DoesNotContain("Payment", body.RootElement.GetRawText(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task RestrictedCaller_ExecutionsWithNoneAllowed_IsAnsweredExactlyAsAMissingInstance()
	{
		RecordingWorkflowStore hidden = new() { Executions = [Snapshot("Order", executionId: "e-1"), Snapshot("Order", executionId: "e-2")] };
		RecordingWorkflowStore missing = new() { Executions = [] };
		using WorkflowNameTestHost hiddenHost = new(hidden, new FakeWorkflowNameAuthorizer("Pay*"));
		using WorkflowNameTestHost missingHost = new(missing, new FakeWorkflowNameAuthorizer("Pay*"));
		string route = $"{InstanceRoute(RunFixtures.INSTANCE_ID)}/executions";

		using HttpResponseMessage hiddenResponse = await hiddenHost.GetAsync(route, WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);
		using HttpResponseMessage missingResponse = await missingHost.GetAsync(route, WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
		await AssertSameAnswerAsync(missingResponse, hiddenResponse).ConfigureAwait(true);
	}

	[Fact]
	public async Task RestrictedCaller_ExecutionsOfAnEntity_AreFilteredByTheEntityNameToo()
	{
		RecordingWorkflowStore store = new() { Executions = [Snapshot("Order", _entityId)] };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order"));

		using HttpResponseMessage response = await host.GetAsync($"{InstanceRoute(_entityId)}/executions", WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task UnrestrictedCaller_IsServedAsBefore_WithOneStoreCallPerRead()
	{
		RecordingWorkflowStore store = new() { Snapshot = Snapshot("Anything"), Executions = [Snapshot("A", executionId: "e-1"), Snapshot("B", executionId: "e-2")] };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		using HttpResponseMessage instance = await host.GetAsync(InstanceRoute(RunFixtures.INSTANCE_ID), WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);
		using HttpResponseMessage executions = await host.GetAsync($"{InstanceRoute(RunFixtures.INSTANCE_ID)}/executions", WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, instance.StatusCode);
		Assert.Equal(HttpStatusCode.OK, executions.StatusCode);
		Assert.Equal(1, store.StateReads);
		using JsonDocument body = JsonDocument.Parse(await executions.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(2, body.RootElement.GetArrayLength());
	}

	[Fact]
	public async Task NoAuthorizerRegistered_IsServedAsBefore()
	{
		RecordingWorkflowStore store = new() { Snapshot = Snapshot("Anything") };
		using WorkflowNameTestHost host = new(store, authorizer: null);

		using HttpResponseMessage response = await host.GetAsync(InstanceRoute(RunFixtures.INSTANCE_ID), WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	public async Task RestrictedCaller_WithAnEntityCallInstance_IsHidden()
	{
		RecordingWorkflowStore store = new() { Snapshot = Snapshot(WorkflowNamePatterns.ENTITY_CALL_WORKFLOW_NAME) };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Workflow/*"));

		using HttpResponseMessage response = await host.GetAsync(InstanceRoute(RunFixtures.INSTANCE_ID), WorkflowApiPolicies.WORKFLOWS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	/// <summary>Asserts two responses have the same status, the same headers (the clock aside) and the same body.</summary>
	private static async Task AssertSameAnswerAsync(HttpResponseMessage expected, HttpResponseMessage actual)
	{
		Assert.Equal(expected.StatusCode, actual.StatusCode);
		Assert.Equal(Describe(expected), Describe(actual));
		Assert.Equal(
			WithoutTraceId(await expected.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)),
			WithoutTraceId(await actual.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)));
	}

	/// <summary>Blanks the trace id of a problem body, the one part that differs for every request.</summary>
	private static string WithoutTraceId(string body) => TraceIdPattern().Replace(body, "\"traceId\":\"\"");

	[GeneratedRegex("\"traceId\":\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex TraceIdPattern();

	private static List<string> Describe(HttpResponseMessage response)
		=> [.. response.Headers.Concat(response.Content.Headers)
			.Where(static header => !string.Equals(header.Key, "Date", StringComparison.OrdinalIgnoreCase))
			.OrderBy(static header => header.Key, StringComparer.OrdinalIgnoreCase)
			.Select(static header => $"{header.Key}: {string.Join(",", header.Value)}")];
}
