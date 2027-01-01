// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.FleetAndInventory;

/// <summary>Entry point of the fleet sample: list the devices of an inventory source and run one operation on all of them.</summary>
[SuppressMessage("Globalization", "CA1303:Do not pass literals as localized parameters", Justification = "A console sample prints English text.")]
internal static class Program
{
	// The last device of the inventory has no in-memory device, so it shows how one failure is reported.
	private static readonly (string Name, string Site, string? Version)[] _fleet =
	[
		("ams-sw1", "ams", "4.2.1"),
		("ams-sw2", "ams", "4.2.1"),
		("lon-sw1", "lon", "4.1.0"),
		("lon-sw2", "lon", null),
	];

	private static async Task<int> Main()
	{
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(1));
		Dictionary<string, LoopbackDevice> devices = new(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string?> settings = new(StringComparer.Ordinal);
		for (int index = 0; index < _fleet.Length; index++)
		{
			(string name, string site, string? version) = _fleet[index];
			string host = $"{name}.example.com";
			if (version is not null)
			{
				devices[host] = new LoopbackDevice($"{name}> ").Respond("show version", $"Loopback OS {version}\nUptime: 1 day");
			}

			// The inventory of the sample: entries of the section NetTiller:Inventory, as an application's configuration holds them.
			string section = $"NetTiller:Inventory:{index}:";
			settings[section + "name"] = name;
			settings[section + "host"] = host;
			settings[section + "port"] = "4000";
			settings[section + "deviceType"] = SampleNames.DEVICE_TYPE;
			settings[section + "attributes:site"] = site;
		}

		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
		_ = services
			.AddNetTiller()
			.UseCustomProtocol("NetTiller.FleetAndInventory", SampleTransportFactory.Descriptor, new LoopbackFleetTransportFactory(devices))
			.AddSampleDriver()
			.UseTextExtractTemplates(static _ => { })
			.AddSampleTemplates()
			.ConfigureState(static state => state.AddConfigurationInventorySource());

		ServiceProvider provider = services.BuildServiceProvider();
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(false);

		// 1. Read the inventory. NetTiller reads a source only when the application asks.
		IDeviceInventorySource source = provider.GetRequiredService<InventorySourceRegistry>().All[0];
		List<DeviceTarget> targets = [];
		await foreach (DeviceInventoryEntry entry in source.ListAsync(limit.Token).ConfigureAwait(false))
		{
			Console.WriteLine($"Inventory: {entry.Name} {entry.Host}:{entry.Port} site={entry.Attributes.GetValueOrDefault("site")}");
			targets.Add(entry.ToTarget());
		}

		// 2. Run one operation on every device, two at a time.
		FleetRunner runner = provider.GetRequiredService<FleetRunner>();
		IReadOnlyList<FleetResult<string>> results = await runner.RunAsync(
			targets,
			static async (_, session, cancellationToken) =>
			{
				CommandResult result = await session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true }, cancellationToken).ConfigureAwait(false);
				return result.Parsed is [ParsedRecord record, ..] ? record.Values["version"] : "unknown";
			},
			new FleetOptions { MaxDegreeOfParallelism = 2, PerTargetTimeout = TimeSpan.FromSeconds(30) },
			limit.Token).ConfigureAwait(false);

		// 3. One result for each device, in the order of the targets.
		foreach (FleetResult<string> result in results)
		{
			Console.WriteLine(result.Succeeded
				? $"{result.Target.Name}: version {result.Value}"
				: $"{result.Target.Name}: {result.Outcome}, {result.Error?.Message}");
		}

		int succeeded = results.Count(static result => result.Succeeded);
		Console.WriteLine($"{succeeded} of {results.Count} devices answered.");

		bool asExpected = results.Count == _fleet.Length && succeeded == devices.Count && devices.Values.All(static device => device.OpenConnections == 0);
		return asExpected ? 0 : 1;
	}
}
