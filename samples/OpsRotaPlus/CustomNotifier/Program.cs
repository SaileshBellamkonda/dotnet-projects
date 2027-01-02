// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.OpsRotaPlus.CustomNotifier;

/// <summary>The entry point.</summary>
internal static class Program
{
	private static Task Main() => RunAsync(Console.Out);

	/// <summary>Starts the stand-in gateway and sends two messages through the adapter.</summary>
	/// <param name="output">Where the sample tells what happened.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when both were sent.</returns>
	internal static async Task RunAsync(TextWriter output, CancellationToken cancellationToken = default)
	{
		StandInGateway gateway = await StandInGateway.StartAsync(cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable gatewayLifetime = gateway.ConfigureAwait(false);

		ServiceCollection services = new();
		services.AddGatewaySms(options =>
		{
			options.BaseAddress = gateway.Address;
			options.ApiKey = gateway.ApiKey;
		});
		ServiceProvider provider = services.BuildServiceProvider();
		await using ConfiguredAsyncDisposable providerLifetime = provider.ConfigureAwait(false);

		// The rest of an application sees the contract only.
		IOpsRotaPlusSmsNotificationService sms = provider.GetRequiredService<IOpsRotaPlusSmsNotificationService>();

		foreach (string number in (string[])["+15555550100", "+000555550100"])
		{
			string? id = await sms.SendSmsAsync(number, "Disk almost full on web-1.", cancellationToken).ConfigureAwait(false);
			await output.WriteLineAsync(id is null ? $"{number}: the gateway did not accept it." : $"{number}: accepted as {id}.").ConfigureAwait(false);
		}

		foreach (GatewayMessage message in gateway.Received)
		{
			await output.WriteLineAsync($"The gateway received for {message.To}: {message.Text}").ConfigureAwait(false);
		}
	}
}
