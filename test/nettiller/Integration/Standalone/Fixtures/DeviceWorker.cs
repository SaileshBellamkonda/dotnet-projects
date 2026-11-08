// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// A worker service of a Generic Host (no ASP.NET Core) that uses <see cref="INetTillerClient"/> from a <see cref="BackgroundService"/>, the way a backup or monitoring job
/// does: it runs one command, reports the outcome, and then optionally runs a command that never finishes, to be cancelled by the host stopping.
/// </summary>
/// <param name="client">The injected client.</param>
/// <param name="report">Where the worker reports what happened.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the host through dependency injection.")]
internal sealed class DeviceWorker(INetTillerClient client, DeviceWorkerReport report) : BackgroundService
{
	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A background service reports every failure to the test that observes it; nothing may escape into the host.")]
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		try
		{
			CommandResult result = await client.SendCommandAsync(report.Target, "show version", cancellationToken: stoppingToken).ConfigureAwait(false);
			_ = report.Result.TrySetResult(result);

			if (report.ThenStall)
			{
				_ = await client.SendCommandAsync(
					report.Target,
					StandaloneApp.StallCommand,
					new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(60) },
					stoppingToken).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
		{
			_ = report.Cancelled.TrySetResult();
		}
		catch (Exception ex)
		{
			_ = report.Result.TrySetException(ex);
		}
	}
}
