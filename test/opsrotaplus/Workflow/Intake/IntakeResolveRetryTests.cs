// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Runtime.CompilerServices;

using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.Workflow;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// Tests a resolve that fails part way while the problem fires again. The engine runs the step again, and that run must
/// still end with an open alert that escalates.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class IntakeResolveRetryTests
{
	private static readonly DateTimeOffset Later = Deliveries.Start.AddHours(1);

	private static Task<IntakeHost> HostAsync(StartFault? starts = null)
		=> IntakeHost.StartAsync(worker: false, more: (services, _) => starts?.AddTo(services));

	// The resolve of the first firing, during which the problem fires again.
	private static async Task<ApplyAlertRequestV1> FiredAgainWhileResolvingAsync(IntakeHost host, Action arm)
	{
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a"))).ConfigureAwait(false);
		host.Alerts.BeforeResolve = async () =>
		{
			await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", startsAt: Later))).ConfigureAwait(false);
			arm();
		};

		ParseAlertResultV1 parsed = await host.Steps
			.ParseAlertAsync(new ParseAlertRequestV1(Deliveries.HOOK, Deliveries.Group(Deliveries.Member("a", firing: false))), host.Token)
			.ConfigureAwait(false);
		return new ApplyAlertRequestV1(Deliveries.HOOK, parsed.Routes);
	}

	private static Alert AssertOneOpenAlertThatFires(IntakeHost host)
	{
		Alert open = Assert.Single(host.Alerts.Alerts, alert => alert.Status == AlertStatus.Open);
		Assert.Equal("firing", Assert.Single(open.Data["members"]!.AsArray())!["status"]!.GetValue<string>());
		return open;
	}

	[Fact]
	public async Task AResolveThatFailsAfterItResolved_OpensTheNewerFiringAgain_WhenItIsRunAgain()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		ApplyAlertRequestV1 resolve = await FiredAgainWhileResolvingAsync(
			host, () => host.Alerts.ResolvedReadFault = new InvalidOperationException("The connection was lost."));

		await Assert.ThrowsAsync<IntakeFailedException>(() => host.Steps.ApplyAlertAsync(resolve, host.Token));
		Assert.DoesNotContain(host.Alerts.Alerts, alert => alert.Status == AlertStatus.Open);
		ApplyAlertResultV1 again = await host.Steps.ApplyAlertAsync(resolve, host.Token);
		ApplyAlertResultV1 third = await host.Steps.ApplyAlertAsync(resolve, host.Token);

		Assert.Equal((1, 1), (again.Opened, third.Updated));
		AssertOneOpenAlertThatFires(host);
		Assert.Equal(2, host.Alerts.Alerts.Count);
	}

	[Fact]
	public async Task AReopenThatFails_IsDoneWhenTheResolveIsRunAgain()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		ApplyAlertRequestV1 resolve = await FiredAgainWhileResolvingAsync(host, () => host.Alerts.CreateFault = _ =>
		{
			host.Alerts.CreateFault = null;
			return new InvalidOperationException("The connection was lost.");
		});

		await Assert.ThrowsAsync<IntakeFailedException>(() => host.Steps.ApplyAlertAsync(resolve, host.Token));
		ApplyAlertResultV1 again = await host.Steps.ApplyAlertAsync(resolve, host.Token);

		Assert.Equal(1, again.Opened);
		AssertOneOpenAlertThatFires(host);
	}

	[Fact]
	public async Task AReopenedAlertWhoseRunDidNotStart_GetsItsRunWhenTheResolveIsRunAgain()
	{
		StartFault starts = new();
		IntakeHost host = await HostAsync(starts);
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		ApplyAlertRequestV1 resolve = await FiredAgainWhileResolvingAsync(host, () => starts.FailNext = true);

		await Assert.ThrowsAsync<IntakeFailedException>(() => host.Steps.ApplyAlertAsync(resolve, host.Token));
		Alert reopened = AssertOneOpenAlertThatFires(host);
		Assert.Null(await host.EscalationRunAsync(reopened));
		ApplyAlertResultV1 again = await host.Steps.ApplyAlertAsync(resolve, host.Token);

		Assert.Equal(1, again.Updated);
		Assert.NotNull(await host.EscalationRunAsync(AssertOneOpenAlertThatFires(host)));
	}

	// Its escalation ran out; a resolve of an earlier occurrence is no reason to page again.
	[Fact]
	public async Task AnOlderResolveOfAnUnacknowledgedAlert_DoesNotEscalateAgain()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", startsAt: Later)));
		host.Alerts.Set(host.Alerts.Alerts[0].Id, AlertStatus.Unacknowledged);

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false)));

		Assert.Equal(1, result.Updated);
		Alert alert = Assert.Single(host.Alerts.Alerts);
		Assert.Equal((AlertStatus.Unacknowledged, 1), (alert.Status, alert.RunNumber));
	}

	[Fact]
	public async Task AResolveNeverUndoesAPersonsResolve()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", startsAt: Later)));
		await host.Alerts.Store.ResolveAsync(host.Alerts.Alerts[0].Id, new AlertActor { Name = "person" }, host.Token);

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false)));

		Assert.Equal(1, result.Ignored);
		Assert.Single(host.Alerts.Alerts);
	}

	[Fact]
	public async Task ALateResolveOfAnEarlierOccurrence_OpensNothing_AfterTheSourceResolvedTheLaterOne()
	{
		IntakeHost host = await HostAsync();
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a")));
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", startsAt: Later)));
		await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false, startsAt: Later)));

		ApplyAlertResultV1 result = await host.DeliverAsync(Deliveries.Group(Deliveries.Member("a", firing: false)));

		Assert.Equal(1, result.Ignored);
		Assert.Single(host.Alerts.Alerts);
	}

	/// <summary>A workflow client that fails one start of a run, as a store that is gone for a moment does.</summary>
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy derives from it at run time.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates it.")]
	private class ForwardingClient : DispatchProxy
	{
		private IWorkflowClient? _client;
		private StartFault? _fault;

		public static IWorkflowClient Over(IWorkflowClient client, StartFault fault)
		{
			IWorkflowClient proxy = Create<IWorkflowClient, ForwardingClient>();
			ForwardingClient self = (ForwardingClient)proxy;
			self._client = client;
			self._fault = fault;
			return proxy;
		}

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		{
			if (_fault!.FailNext && targetMethod!.Name == nameof(IWorkflowClient.StartWorkflowAsync))
			{
				_fault.FailNext = false;
				throw new InvalidOperationException("The connection was lost.");
			}

			return targetMethod!.Invoke(_client, BindingFlags.DoNotWrapExceptions, binder: null, args, culture: null);
		}
	}

	private sealed class StartFault
	{
		public bool FailNext { get; set; }

		// Registered ahead of the client of the host, which is then the one behind the proxy.
		public void AddTo(IServiceCollection services)
			=> services.AddSingleton(provider => ForwardingClient.Over(provider.GetRequiredService<WorkflowClient>(), this));
	}
}
