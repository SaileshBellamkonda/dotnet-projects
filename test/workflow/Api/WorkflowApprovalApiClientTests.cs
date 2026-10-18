// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Drives <see cref="IWorkflowApprovalApiClient"/> against the hosted approval routes, so that its contracts are proven
/// to read what the API writes, and the other way round.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowApprovalApiClientTests
{
	private const string GROUP = "operations";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListAndGet_ReadEveryMember()
	{
		FakeApprovalWorkflowStore store = new();
		string first = store.Open(GROUP);
		_ = store.Open(GROUP);
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store);
		using HttpClient http = host.CreateClient();
		IWorkflowApprovalApiClient client = WorkflowApiClientFactory.CreateApprovals(http);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		ApiResponse<WorkflowApprovalPageResponse> page = await client
			.ListApprovalsAsync("default", status: ["Pending"], groupName: [GROUP], instanceId: "inst-1", pageSize: 1, cancellationToken: cancellationToken)
			.ConfigureAwait(true);

		Assert.True(page.IsSuccessStatusCode, (page.Error as ApiException)?.Content);
		Assert.Single(page.Content!.Approvals);
		Assert.NotNull(page.Content.ContinuationToken);

		ApiResponse<WorkflowApprovalPageResponse> next = await client
			.ListApprovalsAsync("default", pageSize: 1, continuationToken: page.Content.ContinuationToken, cancellationToken: cancellationToken)
			.ConfigureAwait(true);

		Assert.NotEqual(page.Content.Approvals[0].ApprovalId, Assert.Single(next.Content!.Approvals).ApprovalId);

		ApiResponse<WorkflowApprovalResponse> one = await client.GetApprovalAsync("default", first, cancellationToken).ConfigureAwait(true);

		WorkflowApproval stored = await store.ReadAsync(first).ConfigureAwait(true);
		WorkflowApprovalResponse read = one.Content!;
		Assert.Equal(first, read.ApprovalId);
		Assert.Equal("inst-1", read.InstanceId);
		Assert.Equal("exec-1", read.ExecutionId);
		Assert.Equal(3, read.TaskScheduledId);
		Assert.Equal(GROUP, read.GroupName);
		Assert.Equal("Restart the core router", read.Description);
		Assert.Equal(stored.Request.RequestedAt, read.RequestedAt.UtcDateTime);
		Assert.Equal(stored.Request.ExpiresAt, read.ExpiresAt.UtcDateTime);
		Assert.Equal("Pending", read.Status);
		Assert.Null(read.Reason);
		Assert.Null(read.DecidedBy);
		Assert.Null(read.CompletedAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Decide_SendsTheDecisionAndReason()
	{
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(GROUP);
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store);
		using HttpClient http = host.CreateClient();
		IWorkflowApprovalApiClient client = WorkflowApiClientFactory.CreateApprovals(http);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		ApiResponse<string> decided = await client
			.DecideApprovalAsync("default", approvalId, new DecideApprovalRequest { Decision = "Deny", Reason = "Change freeze" }, cancellationToken)
			.ConfigureAwait(true);
		ApiResponse<WorkflowApprovalResponse> after = await client.GetApprovalAsync("default", approvalId, cancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, decided.StatusCode);
		Assert.Equal("Denied", after.Content!.Status);
		Assert.Equal("Change freeze", after.Content.Reason);
		Assert.NotNull(after.Content.CompletedAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Decide_AfterTheEngineTimedTheApprovalOut_IsGone()
	{
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(GROUP, expiresIn: TimeSpan.FromMinutes(-1));
		store.RecordDueTimeouts();
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store);
		using HttpClient http = host.CreateClient();
		IWorkflowApprovalApiClient client = WorkflowApiClientFactory.CreateApprovals(http);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		ApiResponse<string> decided = await client
			.DecideApprovalAsync("default", approvalId, new DecideApprovalRequest { Decision = "Approve" }, cancellationToken)
			.ConfigureAwait(true);
		ApiResponse<WorkflowApprovalResponse> after = await client.GetApprovalAsync("default", approvalId, cancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Gone, decided.StatusCode);
		Assert.Equal("TimedOut", after.Content!.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowApprovalApiClient_RegistersTheClient()
	{
		ServiceCollection services = new();
		services.AddWorkflowApprovalApiClient(new Uri("https://workflow.test"));

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotNull(provider.GetRequiredService<IWorkflowApprovalApiClient>());
		Assert.Null(provider.GetService<IWorkflowApiClient>());
	}

	private static Dictionary<string, string?> ApprovalSettings()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableApprovals"] = "true";
		return settings;
	}

	private static WebApplicationFactory<Program> CreateHost(WorkflowApiFactory factory, FakeApprovalWorkflowStore store)
		=> factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store);
			services.AddSingleton<IWorkflowApprovalAuthorizer>(new FakeApprovalAuthorizer { Groups = [GROUP] });
		}));
}
