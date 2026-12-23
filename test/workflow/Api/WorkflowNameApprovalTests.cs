// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that the approval routes show, read and decide only the approvals of executions the caller may see.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: the list asks the store to filter by the name of the
/// requesting execution, so a store that does not declare it can is refused; an approval by id or decision is looked up
/// and then its execution is checked, and one whose execution is hidden, missing or gone answers as a missing approval
/// before anything is returned or applied. The group rule stays and both must allow: it is checked first, and neither
/// failure answers with anything but the plain 404.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WorkflowNameApprovalTests
{
	private const string OPERATIONS = "operations";
	private const string APPROVE = """{"decision":"Approve"}""";

	private static readonly string[] _callerPatterns = ["Orders*", "Pay?"];

	/// <summary>The execution that <see cref="FakeApprovalWorkflowStore.Open"/> asks the approval for.</summary>
	private static WorkflowSnapshot Requester(string name)
		=> RunFixtures.Snapshot(WorkflowStatus.Running, "inst-1", "exec-1") with { Name = name };

	private static NameFilteringApprovalWorkflowStore Store(string requesterName)
		=> new() { Snapshot = Requester(requesterName) };

	[Fact]
	public async Task RestrictedCaller_List_PassesExactlyTheCallersPatterns_AndTheGroupFilter()
	{
		NameFilteringApprovalWorkflowStore store = Store("Orders");
		_ = store.Open(OPERATIONS);
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns), [OPERATIONS]);

		using HttpResponseMessage response = await host.GetAsync("default/approvals", WorkflowApiPolicies.APPROVALS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(_callerPatterns, store.LastApprovalQuery!.AllowedNamePatterns);
		Assert.Equal([OPERATIONS], store.LastApprovalQuery.GroupNames);
	}

	[Fact]
	public async Task RestrictedCaller_List_WithAnEmptyList_PassesAnEmptyListNotNull()
	{
		NameFilteringApprovalWorkflowStore store = Store("Orders");
		_ = store.Open(OPERATIONS);
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(), [OPERATIONS]);

		using HttpResponseMessage response = await host.GetAsync("default/approvals", WorkflowApiPolicies.APPROVALS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.NotNull(store.LastApprovalQuery!.AllowedNamePatterns);
		Assert.Empty(store.LastApprovalQuery.AllowedNamePatterns);
	}

	[Fact]
	public async Task RestrictedCaller_List_OnAStoreWithoutTheMarker_IsRefused_AndTheStoreIsNotAsked()
	{
		FakeApprovalWorkflowStore store = new() { Snapshot = Requester("Orders") };
		_ = store.Open(OPERATIONS);
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns), [OPERATIONS]);

		using HttpResponseMessage response = await host.GetAsync("default/approvals", WorkflowApiPolicies.APPROVALS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Null(store.LastApprovalQuery);
	}

	[Theory]
	[InlineData("*")]
	[InlineData("Orders", "*")]
	public async Task UnrestrictedCaller_List_PassesNoPatterns_EvenOnAStoreWithoutTheMarker(params string[] patterns)
	{
		FakeApprovalWorkflowStore store = new() { Snapshot = Requester("Orders") };
		_ = store.Open(OPERATIONS);
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(patterns), [OPERATIONS]);

		using HttpResponseMessage response = await host.GetAsync("default/approvals", WorkflowApiPolicies.APPROVALS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Null(store.LastApprovalQuery!.AllowedNamePatterns);
		Assert.Equal(0, store.StateReads);
	}

	[Fact]
	public async Task RestrictedCaller_ReadsAnApprovalOfAnAllowedExecution()
	{
		NameFilteringApprovalWorkflowStore store = Store("Orders");
		string approvalId = store.Open(OPERATIONS);
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns), [OPERATIONS]);

		using HttpResponseMessage response = await host.GetAsync($"default/approvals/{approvalId}", WorkflowApiPolicies.APPROVALS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Theory]
	[InlineData("Secret", true)]
	[InlineData("Orders", false)]
	public async Task RestrictedCaller_ApprovalOfAHiddenOrGoneExecution_IsAnsweredAsAMissingApproval(string requesterName, bool requesterExists)
	{
		NameFilteringApprovalWorkflowStore store = Store(requesterName);
		string approvalId = store.Open(OPERATIONS);
		store.Snapshot = requesterExists ? store.Snapshot : null;
		NameFilteringApprovalWorkflowStore none = Store("Orders");
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders"), [OPERATIONS]);
		using WorkflowNameTestHost emptyHost = new(none, new FakeWorkflowNameAuthorizer("Orders"), [OPERATIONS]);

		using HttpResponseMessage read = await host.GetAsync($"default/approvals/{approvalId}", WorkflowApiPolicies.APPROVALS_READ).ConfigureAwait(true);
		using HttpResponseMessage missing = await emptyHost.GetAsync($"default/approvals/{approvalId}", WorkflowApiPolicies.APPROVALS_READ).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
		Assert.Equal(missing.StatusCode, read.StatusCode);
		Assert.Equal(Describe(missing), Describe(read));
		Assert.Equal(
			WithoutTraceId(await missing.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)),
			WithoutTraceId(await read.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)));
	}

	[Fact]
	public async Task RestrictedCaller_DecisionOnAHiddenApproval_Is404_AndIsNotApplied()
	{
		NameFilteringApprovalWorkflowStore store = Store("Secret");
		string approvalId = store.Open(OPERATIONS);
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders"), [OPERATIONS]);

		using HttpResponseMessage response = await host.PostAsync($"default/approvals/{approvalId}/decision", WorkflowApiPolicies.APPROVALS_DECIDE, APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(store.Resolutions);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	[Fact]
	public async Task RestrictedCaller_DecisionOnAnAllowedApproval_IsAccepted()
	{
		NameFilteringApprovalWorkflowStore store = Store("Orders");
		string approvalId = store.Open(OPERATIONS);
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders"), [OPERATIONS]);

		using HttpResponseMessage response = await host.PostAsync($"default/approvals/{approvalId}/decision", WorkflowApiPolicies.APPROVALS_DECIDE, APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Single(store.Resolutions);
	}

	[Theory]
	[InlineData("finance", "Orders")]
	[InlineData(OPERATIONS, "Secret")]
	[InlineData("finance", "Secret")]
	public async Task GroupRule_StaysAndBothMustAllow_OutOfGroupAndHiddenAnswerTheSame(string group, string name)
	{
		// The caller is in the operations group and may see Orders: each case fails one rule or both, and answers the same.
		NameFilteringApprovalWorkflowStore store = Store(name);
		string approvalId = store.Open(group);
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders"), [OPERATIONS]);

		using HttpResponseMessage read = await host.GetAsync($"default/approvals/{approvalId}", WorkflowApiPolicies.APPROVALS_READ).ConfigureAwait(true);
		using HttpResponseMessage decide = await host.PostAsync($"default/approvals/{approvalId}/decision", WorkflowApiPolicies.APPROVALS_DECIDE, APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, decide.StatusCode);
		Assert.Empty(store.Resolutions);
	}

	[Fact]
	public async Task RestrictedCaller_EmptyList_HidesEveryApproval()
	{
		NameFilteringApprovalWorkflowStore store = Store("Orders");
		string approvalId = store.Open(OPERATIONS);
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(), [OPERATIONS]);

		using HttpResponseMessage read = await host.GetAsync($"default/approvals/{approvalId}", WorkflowApiPolicies.APPROVALS_READ).ConfigureAwait(true);
		using HttpResponseMessage decide = await host.PostAsync($"default/approvals/{approvalId}/decision", WorkflowApiPolicies.APPROVALS_DECIDE, APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, decide.StatusCode);
		Assert.Empty(store.Resolutions);
	}

	[Fact]
	public async Task RestrictedCaller_EntityApproval_NeedsTheEntityNameAllowedToo()
	{
		NameFilteringApprovalWorkflowStore store = Store("Orders");
		string approvalId = store.Open(OPERATIONS);
		store.Snapshot = Requester("Orders") with { Instance = new WorkflowInstanceId { InstanceId = EntityInstanceId.Format("Counter", "k1"), ExecutionId = "exec-1" } };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders"), [OPERATIONS]);

		using HttpResponseMessage read = await host.GetAsync($"default/approvals/{approvalId}", WorkflowApiPolicies.APPROVALS_READ).ConfigureAwait(true);

		// The approval names the instance "inst-1"; the state read by id answers with the entity snapshot, whose own id is checked.
		Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
	}

	[Fact]
	public async Task UnrestrictedCaller_ReadAndDecision_MakeNoExtraStateRead()
	{
		FakeApprovalWorkflowStore store = new() { Snapshot = Requester("Anything") };
		string approvalId = store.Open(OPERATIONS);
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"), [OPERATIONS]);

		using HttpResponseMessage read = await host.GetAsync($"default/approvals/{approvalId}", WorkflowApiPolicies.APPROVALS_READ).ConfigureAwait(true);
		using HttpResponseMessage decide = await host.PostAsync($"default/approvals/{approvalId}/decision", WorkflowApiPolicies.APPROVALS_DECIDE, APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, read.StatusCode);
		Assert.Equal(HttpStatusCode.Accepted, decide.StatusCode);
		Assert.Equal(0, store.StateReads);
	}

	private static List<string> Describe(HttpResponseMessage response)
		=> [.. response.Headers.Concat(response.Content.Headers)
			.Where(static header => !string.Equals(header.Key, "Date", StringComparison.OrdinalIgnoreCase))
			.OrderBy(static header => header.Key, StringComparer.OrdinalIgnoreCase)
			.Select(static header => $"{header.Key}: {string.Join(",", header.Value)}")];

	private static string WithoutTraceId(string body) => TraceIdPattern().Replace(body, "\"traceId\":\"\"");

	[GeneratedRegex("\"traceId\":\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex TraceIdPattern();
}
