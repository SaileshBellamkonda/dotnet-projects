// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Net;

using GoldBull.Web.WorkflowDemo.Orders;
using GoldBull.Web.WorkflowDemo.Platform;
using GoldBull.Workflow.Schedules;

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

	[Fact]
	public async Task TheDemo_SeedsOneSchedule_ShowsItOnItsScreens_AndRunsDueSchedules()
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
			using HttpClient http = new() { BaseAddress = demo.ApiAddress };
			IWorkflowScheduleApiClient schedules = WorkflowApiClientFactory.CreateSchedules(http);

			using ApiResponse<WorkflowSchedulePageResponse> page = await schedules.ListSchedulesAsync(DemoHubs.PLATFORM, cancellationToken: TestContext.Current.CancellationToken);
			WorkflowScheduleResponse seeded = Assert.Single(page.Content!.Schedules);
			Assert.Equal(DemoSeeder.RECONCILIATION_SCHEDULE, seeded.Definition.Id);
			Assert.NotNull(seeded.NextDueAt);

			using HttpClient screens = new() { BaseAddress = demo.UiAddress };
			string list = await screens.GetStringAsync(new Uri("hubs/platform/schedules", UriKind.Relative), TestContext.Current.CancellationToken);
			Assert.Contains(DemoSeeder.RECONCILIATION_SCHEDULE, list, StringComparison.Ordinal);
			string detail = await screens.GetStringAsync(new Uri($"hubs/platform/schedules/{DemoSeeder.RECONCILIATION_SCHEDULE}", UriKind.Relative), TestContext.Current.CancellationToken);
			Assert.Contains(NightlyReconciliationWorkflow.NAME, detail, StringComparison.Ordinal);

			// What the schedule starts has to end, or the overlap policy would skip every run after the first.
			using DemoHubDriver platform = new(demo, DemoHubs.PLATFORM);
			using ApiResponse<WorkflowScheduleStartResponse> triggered = await schedules.TriggerScheduleAsync(
				DemoHubs.PLATFORM, DemoSeeder.RECONCILIATION_SCHEDULE, cancellationToken: TestContext.Current.CancellationToken);
			await platform.UntilStatusAsync(triggered.Content!.InstanceId, WorkflowStatus.Completed);

			// Only a scheduler starts a schedule that falls due: one of every minute, for the shortest wait there is.
			using ApiResponse<WorkflowScheduleResponse> created = await schedules.CreateScheduleAsync(
				DemoHubs.PLATFORM,
				seeded.Definition with { Id = "every-minute", Interval = null, Cron = "* * * * *" },
				TestContext.Current.CancellationToken);
			Assert.True(created.IsSuccessStatusCode, created.Error?.Message);
			string due = WorkflowScheduleInstanceId.ForDueTime("every-minute", created.Content!.NextDueAt!.Value);
			await platform.UntilStatusAsync(due, WorkflowStatus.Completed);
		}
	}

	[Fact]
	public async Task TheDemo_DeclaresAPaymentLimitAndTwoWeightedTenants_AndServesTheLimitRoutes()
	{
		DemoDatabaseSeams seams = new(
			static _ => throw new InvalidOperationException("No container may be started."),
			static (_, _) => throw new InvalidOperationException("No database may be asked."));

		RunningDemo demo = await Program.StartAsync(
			DemoFixture.Arguments($"--{DemoOptions.STORE_KEY}=InMemory"),
			seams,
			TestContext.Current.CancellationToken);
		await using (demo.ConfigureAwait(true))
		{
			using HttpClient http = new() { BaseAddress = demo.ApiAddress };
			IWorkflowLimitApiClient client = WorkflowApiClientFactory.CreateLimits(http);

			using ApiResponse<IReadOnlyList<WorkflowLimitDefinitionModel>> limits = await client.ListLimitsAsync(DemoHubs.ORDERS, TestContext.Current.CancellationToken);
			WorkflowLimitDefinitionModel limit = Assert.Single(limits.Content!);
			Assert.Equal(OrdersHubRegistration.PAYMENTS_LIMIT, limit.Name);
			Assert.Equal(2, limit.MaxConcurrent);
			using ApiResponse<WorkflowFairnessSettingsModel> settings = await client.GetFairnessSettingsAsync(DemoHubs.ORDERS, TestContext.Current.CancellationToken);
			Assert.True(settings.Content!.Enabled);

			// No route returns one key's weight, so the store is asked.
			IWorkflowLimitStore store = Assert.IsAssignableFrom<IWorkflowLimitStore>(demo.Api.Services.GetRequiredKeyedService<IWorkflowStore>(DemoHubs.ORDERS));
			WorkflowFairnessKey? heavy = await store.GetFairnessKeyAsync(OrdersHubRegistration.TENANT_A, TestContext.Current.CancellationToken);
			WorkflowFairnessKey? light = await store.GetFairnessKeyAsync(OrdersHubRegistration.TENANT_B, TestContext.Current.CancellationToken);
			Assert.Equal(3, heavy?.Weight);
			Assert.Equal(1, light?.Weight);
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
