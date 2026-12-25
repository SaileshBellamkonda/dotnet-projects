// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Net;

using GoldBull.Web.WorkflowDemo.Orders;

using Npgsql;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// The demo on the in-memory store, as a person starts it: no container engine and no database, so none of these tests
/// skips. The seams throw, so a demo that touches a database fails to start.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoInMemoryTests
{
	[Fact]
	public async Task TheDemo_ServesItsScreensAndTakesASeededReturnThroughItsApproval()
	{
		DemoDatabaseSeams seams = new(
			static _ => throw new InvalidOperationException("No container may be started."),
			static (_, _) => throw new InvalidOperationException("No database may be asked."));

		RunningDemo demo = await Program.StartAsync(
			DemoFixture.Arguments($"--{DemoOptions.STORE_KEY}=InMemory", "--Demo:Seed=true"),
			seams,
			TestContext.Current.CancellationToken);
		await using (demo.ConfigureAwait(true))
		{
			Assert.Null(demo.Api.Services.GetService<DemoDatabase>());
			Assert.Null(demo.Api.Services.GetService<NpgsqlDataSource>());

			using HttpClient http = new();
			using HttpResponseMessage screens = await http.GetAsync(demo.UiAddress, TestContext.Current.CancellationToken);
			Assert.Equal(HttpStatusCode.OK, screens.StatusCode);
			using HttpResponseMessage health = await http.GetAsync(new Uri(demo.ApiAddress, "health"), TestContext.Current.CancellationToken);
			Assert.Equal(HttpStatusCode.OK, health.StatusCode);

			// The same states the seeded runs reach on PostgreSQL.
			using DemoHubDriver orders = new(demo, DemoHubs.ORDERS);
			using DemoHubDriver support = new(demo, DemoHubs.SUPPORT);
			using DemoHubDriver platform = new(demo, DemoHubs.PLATFORM);

			await orders.UntilStageAsync(DemoSeeder.WAITING_ORDER, "shipping");
			await orders.ChildrenAsync(DemoSeeder.WAITING_ORDER, 2);
			await orders.UntilStatusAsync(DemoSeeder.CANCELLED_ORDER, WorkflowStatus.Completed);
			await orders.UntilStageAsync(DemoSeeder.RETURN_TO_APPROVE, "waiting for approval");
			await support.UntilStageAsync(DemoSeeder.OPEN_TICKET, "Acknowledged");
			await support.UntilStatusAsync(DemoSeeder.ONBOARDED_CUSTOMER, WorkflowStatus.Completed);
			await platform.UntilStageAsync(DemoSeeder.RECONCILIATION, "waiting for the next night");
			await platform.UntilStatusAsync(DemoSeeder.FAILED_IMPORT, WorkflowStatus.Failed);

			WorkflowApprovalResponse approval = await PendingApprovalAsync(orders, DemoSeeder.RETURN_TO_APPROVE);
			using ApiResponse<string> decided = await orders.Approvals.DecideApprovalAsync(
				DemoHubs.ORDERS, approval.ApprovalId, new DecideApprovalRequest { Decision = "Approve" }, TestContext.Current.CancellationToken);
			Assert.True(decided.IsSuccessStatusCode, decided.Error?.Message);

			await orders.Client.RaiseEventAsync(DemoSeeder.RETURN_TO_APPROVE, ReturnAndRefundWorkflow.RECEIVED_EVENT, new ParcelReceipt("intact"), TestContext.Current.CancellationToken);
			Assert.Equal(ReturnOutcome.Refunded, (await orders.ResultAsync<ReturnDecision>(DemoSeeder.RETURN_TO_APPROVE)).Outcome);
		}
	}

	private static async Task<WorkflowApprovalResponse> PendingApprovalAsync(DemoHubDriver orders, string instanceId)
	{
		Stopwatch waited = Stopwatch.StartNew();
		while (waited.Elapsed < TimeSpan.FromSeconds(90))
		{
			using ApiResponse<WorkflowApprovalPageResponse> page = await orders.Approvals
				.ListApprovalsAsync(DemoHubs.ORDERS, instanceId: instanceId, cancellationToken: TestContext.Current.CancellationToken)
				.ConfigureAwait(false);
			if (page.Content?.Approvals is [WorkflowApprovalResponse approval, ..])
			{
				return approval;
			}

			await Task.Delay(100, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}

		throw new TimeoutException($"No approval was asked for {instanceId}.");
	}
}
