// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Apps.OpsRotaPlus.Server.Internal;
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Store;
using GoldBull.Workflow;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.Hosting;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>What a running host makes of deliveries: what the receiver refuses, what counts again, and what is kept.</summary>
[Collection(DatabaseCollection.Name)]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The test resumes on the context of the test.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "ServiceHost.SendAsync disposes the request it sends.")]
public sealed class DeliveryHookTests(DatabaseFixture database)
{
	[Fact]
	public async Task ARefusedDelivery_CreatesNoAlert()
	{
		await using ServiceHost host = await ServiceHost.StartAsync(database, static settings => settings["WorkflowApi:Webhooks:alertmanager:MaxBodyBytes"] = "2048");
		string body = Deliveries.Alertmanager("refused");

		HttpStatusCode wrong = await host.SendAsync(Deliveries.Bearer("alertmanager", body, "wrong-token-0123456789abcdef0123456789"));
		HttpStatusCode missing = await host.SendAsync(Deliveries.Bearer("alertmanager", body, token: null));
		HttpStatusCode oversized = await host.SendAsync(Deliveries.Bearer("alertmanager", body + new string(' ', 2048), ServerFactory.HOOK_TOKEN));

		Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.RequestEntityTooLarge), (wrong, missing, oversized));
		Assert.Empty(await host.RunsAsync("OpsRotaPlus/IntakeAlert"));
		Assert.Empty(await host.AlertsAsync());
	}

	[Fact]
	public async Task TheSameBodyAfterAResolve_PastTheWindow_OpensANewAlert()
	{
		await using ServiceHost host = await ServiceHost.StartAsync(database, static settings => settings["WorkflowApi:Webhooks:alertmanager:DeduplicationWindow"] = "00:00:02");
		string body = Deliveries.Alertmanager("again");
		Assert.Equal(HttpStatusCode.Accepted, await host.SendAsync(Deliveries.Bearer("alertmanager", body, ServerFactory.HOOK_TOKEN)));
		IReadOnlyList<Alert> first = await ServiceHost.WaitForAsync(host.AlertsAsync, static alerts => alerts.Count == 1);
		IOpsRotaPlusAlertService alerts = host.Services.GetRequiredService<IOpsRotaPlusAlertService>();
		_ = await alerts.ResolveAsync(first[0].Id, new AlertActor { UserId = host.UserId, Name = "Ada" }, TestContext.Current.CancellationToken);

		await Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		HttpStatusCode answer = await host.SendAsync(Deliveries.Bearer("alertmanager", body, ServerFactory.HOOK_TOKEN));

		Assert.Equal(HttpStatusCode.Accepted, answer);
		IReadOnlyList<Alert> both = await ServiceHost.WaitForAsync(host.AlertsAsync, static list => list.Count == 2);
		Assert.Single(both, static alert => alert.Status != AlertStatus.Resolved);
	}

	[Fact]
	public async Task RemovingFinishedRuns_KeepsTheFailedOnes()
	{
		// A failed intake is the record of a page that may have been lost, so only somebody who looked at it removes it.
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using ServiceHost host = await ServiceHost.StartAsync(database);
		_ = await host.SendAsync(Deliveries.Bearer("alertmanager", Deliveries.Alertmanager("kept"), ServerFactory.HOOK_TOKEN));
		_ = await host.SendAsync(Deliveries.Bearer("alertmanager", "{ \"version\": \"unreadable\" }", ServerFactory.HOOK_TOKEN));
		_ = await ServiceHost.WaitForAsync(
			() => host.RunsAsync("OpsRotaPlus/IntakeAlert"),
			static runs => runs.Count == 2 && runs.All(static run => run.Status.IsTerminal()));

		WorkflowStoreMaintenanceOptions options = new();
		HostRetention.Configure(options);
		IWorkflowStore store = host.Services.GetRequiredService<IWorkflowStore>();
		DateTime later = DateTime.UtcNow.AddDays(1);
		_ = await store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = DateTime.UnixEpoch, CreatedTimeTo = later, CompletedTimeTo = later, RuntimeStatus = options.PurgeStatuses },
			cancellationToken);

		IReadOnlyList<WorkflowSnapshot> left = await host.RunsAsync("OpsRotaPlus/IntakeAlert");
		Assert.Equal(WorkflowStatus.Failed, Assert.Single(left).Status);
		Assert.Equal(TimeSpan.FromDays(14), options.TerminalRetention);
		Assert.Contains(host.Services.GetServices<IHostedService>(), static service => service.GetType().Name == "WorkflowStoreMaintenanceHostedService");
	}
}
