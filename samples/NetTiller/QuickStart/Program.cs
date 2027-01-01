// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.QuickStart;

/// <summary>Entry point of the NetTiller quick start: register, connect, run a command and parse its output.</summary>
[SuppressMessage("Globalization", "CA1303:Do not pass literals as localized parameters", Justification = "A console sample prints English text.")]
internal static class Program
{
	private static async Task<int> Main()
	{
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(1));

		// The device is in memory: it prints a prompt and answers the commands scripted here.
		LoopbackDevice device = new LoopbackDevice("core-sw1> ")
			.Respond("show version", "Loopback OS 4.2.1\nUptime: 12 days, 3 hours");

		ServiceCollection services = new();

		// 1. Register: the core, one session protocol, the driver of the platform and a template engine for structured output.
		_ = services
			.AddNetTiller(static options => options.DeviceType = SampleNames.DEVICE_TYPE)
			.UseSampleProtocol(device)
			.AddSampleDriver()
			.UseTextExtractTemplates(static _ => { })
			.AddSampleTemplates();

		ServiceProvider provider = services.BuildServiceProvider();
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(false);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// The loopback transport has no default port, so the target names one; nothing listens on it.
		DeviceTarget target = new("core-sw1.example.com", 4000, Name: "core-sw1");

		try
		{
			// 2. Connect: log in, prepare the shell and close again.
			DeviceProbeResult probe = await client.TestConnectionAsync(target, limit.Token).ConfigureAwait(false);
			Console.WriteLine($"Connected: {probe.Connected}");

			// 3. Run a command and 4. parse its output with the template of the sample.
			CommandResult result = await client.SendCommandAsync(target, "show version", new CommandOptions { ParseOutput = true }, limit.Token).ConfigureAwait(false);
			Console.WriteLine($"Prompt: {result.Prompt?.Trim()}");
			Console.WriteLine("Raw output:");
			Console.WriteLine(result.Output);

			if (result.Parsed is not { Count: > 0 } records)
			{
				await Console.Error.WriteLineAsync($"The output was not parsed: {result.ParseError}").ConfigureAwait(false);
				return 1;
			}

			Console.WriteLine("Parsed record:");
			foreach ((string field, string value) in records[0].Values)
			{
				Console.WriteLine($"  {field} = {value}");
			}

			return probe.Connected && device.OpenConnections == 0 ? 0 : 1;
		}
		catch (NetTillerException exception)
		{
			await Console.Error.WriteLineAsync($"{exception.GetType().Name}: {exception.Message}").ConfigureAwait(false);
			return 1;
		}
	}
}
