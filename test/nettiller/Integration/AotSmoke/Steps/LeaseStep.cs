// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The session lease against a real socket, in the domain whose device has one slot, a short wait for it and a pool: a lease takes the slot from an idle pooled session, a command runs
/// on the leased session, a second open is refused while the lease is held, the facilities of the packages are resolved through the lease (offered, declined, circular, failing, never
/// offered), disposing the lease frees the slot and disposes the facilities, and a call that does not use the pool closes an idle pooled session to get its slot. The host selects the in-memory lease store, so the
/// leases are granted, renewed and released by the store-backed coordinator, and the heartbeat and the store calls of that path are part of the smoke.
/// </summary>
internal static class LeaseStep
{
	// The counters this step moves itself; the others (grants, held slots) also count the traffic and the idle pooled sessions of the steps before.
	private static readonly HashSet<string> _reportedHealthData = new(StringComparer.Ordinal) { "busyRejections", "lostLeases", "waiters", "evictions", "healthCheckFailures" };

	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static async Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("lease");
		INetTillerDeviceClient client = host.SlotDeviceClient();
		INetTillerClient commands = host.SlotClient();
		ScriptedTelnetDevice device = host.SlotDevice;
		DeviceTarget target = new(ScriptedTelnetDevice.Host, device.Port, "cisco_ios");
		SmokeOutput.Check("the client that opens leases is the client of the domain", ReferenceEquals(client, commands));
		SmokeOutput.Check("the unkeyed device client is the client of the default domain", ReferenceEquals(host.Provider.GetRequiredService<INetTillerDeviceClient>(), host.DefaultClient()));

		// An idle pooled session holds the only slot of the device.
		_ = await commands.SendCommandAsync(target, "show version", cancellationToken: cancellationToken);
		SmokeOutput.Fact("logins after a pooled command", SmokeOutput.Number(device.Logins.Count));

		long evictions = Measured(host, NetTillerTelemetryNames.METRIC_POOL_EVICTIONS);
		long held = Measured(host, NetTillerTelemetryNames.METRIC_LEASE_HELD);
		await using (DeviceSessionLease lease = await client.OpenAsync(target, cancellationToken: cancellationToken))
		{
			SmokeOutput.Fact("idle pooled sessions closed for the open", SmokeOutput.Number(Measured(host, NetTillerTelemetryNames.METRIC_POOL_EVICTIONS) - evictions));
			SmokeOutput.Fact("logins after the open", SmokeOutput.Number(device.Logins.Count));
			SmokeOutput.Fact("leases held", SmokeOutput.Number(Measured(host, NetTillerTelemetryNames.METRIC_LEASE_HELD) - held));
			SmokeOutput.Check("the identity of the lease names the device", lease.Identity.Contains(ScriptedTelnetDevice.Host, StringComparison.Ordinal));
			SmokeOutput.Fact("fence token is positive", SmokeOutput.YesNo(lease.FenceToken > 0));
			SmokeOutput.Fact("lease lost", SmokeOutput.YesNo(lease.LostToken.IsCancellationRequested));

			CommandResult result = await lease.Session.SendCommandAsync("show version", cancellationToken: cancellationToken);
			SmokeOutput.Fact("command on the leased session", result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0]);
			SmokeOutput.Fact("prompt of the leased session", result.Prompt ?? "(none)");

			await ReportBusyOpenAsync(client, target, cancellationToken);
			SmokeOutput.Fact("leases held after the refused open", SmokeOutput.Number(Measured(host, NetTillerTelemetryNames.METRIC_LEASE_HELD) - held));
			SmokeOutput.Fact("logins after the refused open", SmokeOutput.Number(device.Logins.Count));

			await ReportCapabilitiesAsync(host, lease, cancellationToken);
			await lease.DisposeAsync();
			SmokeOutput.Fact("lease facility events", string.Join(',', host.Provider.GetRequiredService<SmokeFacilityLog>().Events.Where(static text => text.StartsWith("facility", StringComparison.Ordinal))));
			SmokeOutput.Fact("leases held after the dispose", SmokeOutput.Number(Measured(host, NetTillerTelemetryNames.METRIC_LEASE_HELD) - held));
			ReportDisposedLease(lease);
			await lease.DisposeAsync();
			SmokeOutput.Check("a second dispose does nothing", true);
		}

		// The slot is free again: a lease with options of its own opens at once.
		DeviceOpenOptions options = new() { Enable = false, LeaseTtl = TimeSpan.FromMinutes(2) };
		await using (DeviceSessionLease second = await client.OpenAsync(target, options, cancellationToken))
		{
			CommandResult result = await second.Session.SendCommandAsync("terminal length 0", cancellationToken: cancellationToken);
			SmokeOutput.Fact("second lease runs a command", result.Command);
		}

		SmokeOutput.Fact("logins after the second lease", SmokeOutput.Number(device.Logins.Count));
		try
		{
			_ = new DeviceOpenOptions { LeaseTtl = TimeSpan.Zero };
			SmokeOutput.Fail("a lease time of zero was accepted");
		}
		catch (ArgumentOutOfRangeException ex)
		{
			SmokeOutput.Fact("a lease time of zero", ex.GetType().Name + " for " + ex.ParamName);
		}

		await ReportProbePathAsync(host, commands, target, cancellationToken);
		await ReportHealthAsync(host, cancellationToken);
		ReportTelemetry(host, held);
	}

	private static long Measured(SmokeHost host, string instrument) => host.Measurements.TryGetValue(instrument, out long total) ? total : 0;

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The step reports the type of whatever a refused call threw.")]
	private static async Task ReportBusyOpenAsync(INetTillerDeviceClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		try
		{
			await using DeviceSessionLease refused = await client.OpenAsync(target, cancellationToken: cancellationToken);
			SmokeOutput.Fail("a second open was granted while the lease was held");
		}
		catch (DeviceBusyException ex)
		{
			SmokeOutput.Fact("second open while the lease is held", ex.GetType().Name + ", " + ex.FailureKind + ", retriable: " + SmokeOutput.YesNo(ex.IsRetriable));
		}
	}

	private static async Task ReportCapabilitiesAsync(SmokeHost host, DeviceSessionLease lease, CancellationToken cancellationToken)
	{
		ISmokeFacility? facility = await lease.GetCapabilityAsync<ISmokeFacility>(cancellationToken);
		SmokeOutput.Fact("facility of the package", facility?.Description ?? "(none)");
		SmokeOutput.Check("the same facility comes back for the life of the lease", ReferenceEquals(facility, await lease.GetCapabilityAsync<ISmokeFacility>(cancellationToken)));
		SmokeOutput.Fact("facility disposed while the lease is held", SmokeOutput.YesNo(facility?.IsDisposed ?? true));

		ISshChannelProvider? channel = await lease.GetCapabilityAsync<ISshChannelProvider>(cancellationToken);
		IFileTransferProvider? transfer = await lease.GetCapabilityAsync<IFileTransferProvider>(cancellationToken);
		ISmokeUnofferedFacility? unoffered = await lease.GetCapabilityAsync<ISmokeUnofferedFacility>(cancellationToken);
		SmokeOutput.Fact("ssh channel on a telnet lease", channel is null ? "(declined)" : "offered");
		SmokeOutput.Fact("file transfer on a telnet lease", transfer is null ? "(declined)" : "offered");
		SmokeOutput.Fact("facility no package offers", unoffered is null ? "(none)" : "offered");

		await ReportProviderFailureAsync("failing provider", () => lease.GetCapabilityAsync<ISmokeBrokenFacility>(cancellationToken).AsTask(), cancellationToken);
		await ReportProviderFailureAsync("circular provider", () => lease.GetCapabilityAsync<ISmokeCircularFacility>(cancellationToken).AsTask(), cancellationToken);

		long failures = Measured(host, NetTillerTelemetryNames.METRIC_CAPABILITY_FAILURES);
		SmokeOutput.Fact("capability failures counted", SmokeOutput.Number(failures));
		string[] logged = [.. SmokeLogs.Entries.Where(static entry => entry.EventId == 10000).Select(static entry => entry.Level + ": " + entry.Message)];
		SmokeOutput.Fact("capability failures logged", SmokeOutput.Number(logged.Length));
		SmokeOutput.Check("no log entry of a provider failure carries what the provider wrote", logged.All(static message => !message.Contains(SmokeBrokenProvider.SECRET, StringComparison.Ordinal)));
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The step reports the type of whatever a refused call threw.")]
	private static async Task ReportProviderFailureAsync(string what, Func<Task> request, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		try
		{
			await request();
			SmokeOutput.Fail(what + " did not fail");
		}
		catch (NetTillerException ex)
		{
			SmokeOutput.Fact(what, ex.GetType().Name + ", " + ex.FailureKind + ", retriable: " + SmokeOutput.YesNo(ex.IsRetriable));
			SmokeOutput.Fact("  message", ex.Message);
			SmokeOutput.Fact("  inner", ex.InnerException?.GetType().Name ?? "(none)");
			SmokeOutput.Check("the failure of the " + what + " carries nothing the provider wrote", !ex.ToString().Contains(SmokeBrokenProvider.SECRET, StringComparison.Ordinal));
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The step reports the type of whatever a refused call threw.")]
	private static void ReportDisposedLease(DeviceSessionLease lease)
	{
		try
		{
			_ = lease.Session;
			SmokeOutput.Fail("the session of a disposed lease was handed out");
		}
		catch (ObjectDisposedException ex)
		{
			SmokeOutput.Fact("session of a disposed lease", ex.GetType().Name);
		}

		SmokeOutput.Check("the identity of a disposed lease is still readable", lease.Identity.Length > 0);
	}

	private static async Task ReportProbePathAsync(SmokeHost host, INetTillerClient commands, DeviceTarget target, CancellationToken cancellationToken)
	{
		ScriptedTelnetDevice device = host.SlotDevice;

		// A pooled command leaves an idle session that holds the only slot. A probe does not use the pool: it asks for the slot without waiting, is refused, closes the idle session
		// and asks again.
		_ = await commands.SendCommandAsync(target, "show version", cancellationToken: cancellationToken);
		long evictions = Measured(host, NetTillerTelemetryNames.METRIC_POOL_EVICTIONS);
		long logins = device.Logins.Count;

		DeviceProbeResult probe = await commands.TestConnectionAsync(target, cancellationToken);
		SmokeOutput.Fact("probe with an idle pooled session connected", SmokeOutput.YesNo(probe.Connected));
		SmokeOutput.Fact("probe prompt", probe.Prompt ?? "(none)");
		SmokeOutput.Fact("idle pooled sessions closed for the probe", SmokeOutput.Number(Measured(host, NetTillerTelemetryNames.METRIC_POOL_EVICTIONS) - evictions));
		SmokeOutput.Fact("logins of the probe", SmokeOutput.Number(device.Logins.Count - logins));

		// With nothing idle the probe asks once and takes the free slot.
		evictions = Measured(host, NetTillerTelemetryNames.METRIC_POOL_EVICTIONS);
		DeviceProbeResult again = await commands.TestConnectionAsync(target, cancellationToken);
		SmokeOutput.Fact("probe without an idle pooled session connected", SmokeOutput.YesNo(again.Connected));
		SmokeOutput.Fact("idle pooled sessions closed for the second probe", SmokeOutput.Number(Measured(host, NetTillerTelemetryNames.METRIC_POOL_EVICTIONS) - evictions));
	}

	private static async Task ReportHealthAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		// The lease checks see every grant and release of the coordinator, the ones of leases included: the refused open counts as a busy rejection and nothing is held any more.
		foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateRegistrations([null]).Where(static registration => registration.Name is "nettiller-leases" or "nettiller-pool"))
		{
			HealthCheckResult result = await registration.Factory(host.Provider).CheckHealthAsync(new HealthCheckContext { Registration = registration }, cancellationToken);
			SmokeOutput.Fact(registration.Name, result.Status.ToString());
			SmokeOutput.Fact("  data", string.Join(',', result.Data.Where(static pair => _reportedHealthData.Contains(pair.Key)).OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => pair.Key + "=" + pair.Value)));
		}
	}

	private static void ReportTelemetry(SmokeHost host, long heldBefore)
	{
		SmokeOutput.Fact("leases held at the end", SmokeOutput.Number(Measured(host, NetTillerTelemetryNames.METRIC_LEASE_HELD) - heldBefore));
		SmokeOutput.Fact("leases lost", SmokeOutput.Number(Measured(host, NetTillerTelemetryNames.METRIC_LEASE_LOST)));
		SmokeOutput.Check("no log entry carries a secret", SmokeLogs.Entries.All(static entry => !entry.Message.Contains(ScriptedTelnetDevice.ACCOUNT_PASSWORD, StringComparison.Ordinal)));
	}
}
