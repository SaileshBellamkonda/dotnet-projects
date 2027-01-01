// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The standalone guarantee: the standalone NetTiller product in a plain Generic Host (no ASP.NET Core): a <see cref="BackgroundService"/> uses <see cref="INetTillerClient"/> from dependency
/// injection against a real SSH server, and stopping the host cancels what the worker has in flight.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GenericHostWorkerTests
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	private static readonly ScriptedServerOptions _stallingServer = new() { Stall = static line => line.StartsWith(StandaloneApp.StallCommand, StringComparison.Ordinal) };

	#region BackgroundService

	/// <summary>
	/// Verifies that a hosted worker runs a command through the injected client against a real SSH server, and that the host stops cleanly afterwards.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Worker_RunsACommandThroughTheInjectedClientAndTheHostStopsCleanly()
	{
		// Arrange
		await using ScriptedSshServer server = await DeviceScenarios.For("cisco_ios").StartServerAsync(customize: device => device.Outputs["show version"] = RealisticShowVersion.Lines, cancellationToken: TestContext.Current.CancellationToken);
		DeviceWorkerReport report = new(new DeviceTarget(ScriptedSshServer.Host, server.Port, "cisco_ios"), ThenStall: false);
		using IHost host = BuildHost(server, report);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		await host.StartAsync(limit.Token);
		CommandResult result = await report.Result.Task.WaitAsync(TestTime.Soon, limit.Token);
		await host.StopAsync(limit.Token);

		// Assert
		Assert.Contains(RealisticShowVersion.SERIAL, result.Output, StringComparison.Ordinal);
		Assert.Equal([ScriptedCredentials.USER], server.Logins);
		Assert.True(await server.WaitUntilIdleAsync(TestTime.Soon, limit.Token), "The worker left a connection open.");
	}

	/// <summary>
	/// Verifies that stopping the host while the worker's command is still running cancels the operation through the stopping token, that the stop finishes promptly, and that
	/// the per-device slot is released so the device is usable through the same client afterwards.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Worker_WhenTheHostStopsMidCommand_CancelsTheOperationAndReleasesTheSlot()
	{
		// Arrange
		await using ScriptedSshServer server = await DeviceScenarios.For("cisco_ios").StartServerAsync(_stallingServer, device => device.Outputs["show version"] = RealisticShowVersion.Lines, cancellationToken: TestContext.Current.CancellationToken);
		DeviceWorkerReport report = new(new DeviceTarget(ScriptedSshServer.Host, server.Port, "cisco_ios"), ThenStall: true);
		using IHost host = BuildHost(server, report);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);
		await host.StartAsync(limit.Token);
		_ = await report.Result.Task.WaitAsync(TestTime.Soon, limit.Token);
		await WaitUntilAsync(() => server.StalledLines.Count > 0, limit.Token);
		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		await host.StopAsync(limit.Token);
		TimeSpan stopped = stopwatch.Elapsed;
		await report.Cancelled.Task.WaitAsync(TestTime.Soon, limit.Token);
		CommandResult next = await host.Services.GetRequiredService<INetTillerClient>().SendCommandAsync(report.Target, "show version", cancellationToken: limit.Token);

		// Assert
		Assert.True(stopped < TimeSpan.FromSeconds(15), $"Stopping the host took {stopped}.");
		Assert.Contains(RealisticShowVersion.SERIAL, next.Output, StringComparison.Ordinal);
	}

	#endregion

	private static IHost BuildHost(ScriptedSshServer server, DeviceWorkerReport report)
	{
		HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
		builder.Services.AddNetTillerWithDefaultDrivers(options => ScriptedClient.ApplyDefaults(options, server, "cisco_ios")).UseSshProtocol(ssh => ScriptedClient.ApplySshDefaults(ssh, server));
		builder.Services.AddSingleton(report);
		builder.Services.AddHostedService<DeviceWorker>();
		return builder.Build();
	}

	private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(TestTime.Soon);
		while (!condition())
		{
			await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
		}
	}
}
