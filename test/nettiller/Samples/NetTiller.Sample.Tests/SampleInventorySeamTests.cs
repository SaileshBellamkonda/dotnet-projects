// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The inventory source of the sample, through the registry that a host reads: the source lists the loopback device, and an entry becomes a target that the real client reaches.
/// </summary>
public sealed class SampleInventorySeamTests
{
	private static async Task<List<DeviceInventoryEntry>> ListAsync(IDeviceInventorySource source)
	{
		List<DeviceInventoryEntry> entries = [];
		await foreach (DeviceInventoryEntry entry in source.ListAsync(SampleHost.Ct))
		{
			entries.Add(entry);
		}

		return entries;
	}

	[Fact]
	public async Task Registry_ListsTheSourceOfTheSample_WithTheLoopbackDevice()
	{
		SampleParts sample = new();
		using ServiceProvider provider = SampleHost.Build(sample);

		IDeviceInventorySource source = Assert.Single(provider.GetRequiredService<InventorySourceRegistry>().All);
		DeviceInventoryEntry entry = Assert.Single(await ListAsync(source));

		Assert.Equal("loopback", source.Name);
		Assert.Equal("loopback-1", entry.Name);
		Assert.Equal(SampleHost.HOST, entry.Host);
		Assert.Equal(SampleHost.PORT, entry.Port);
		Assert.Equal(SampleNames.DEVICE_TYPE, entry.DeviceType);
	}

	[Fact]
	public async Task Entry_BecomesATargetThatTheClientReaches()
	{
		SampleParts sample = new();
		_ = sample.Device.Respond("show clock", "12:00:00");
		using ServiceProvider provider = SampleHost.Build(sample);
		IDeviceInventorySource source = Assert.Single(provider.GetRequiredService<InventorySourceRegistry>().All);
		DeviceTarget target = Assert.Single(await ListAsync(source)).ToTarget();

		CommandResult result = await SampleHost.Client(provider).SendCommandAsync(target, "show clock", cancellationToken: SampleHost.Ct);

		Assert.Equal("12:00:00", result.Output.Trim());
		Assert.Equal(1, sample.Device.Connections);
		Assert.Equal(0, sample.Device.OpenConnections);
	}

	[Fact]
	public void Registry_WithTheSampleInTwoCredentialDomains_ListsTheSourceOnce()
	{
		SampleParts sample = new();
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(sample);
		_ = services.AddNetTiller(serviceKey: "lab").AddSampleParts(sample);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Single(provider.GetServices<IDeviceInventorySource>());
		Assert.Single(provider.GetRequiredService<InventorySourceRegistry>().All);
	}

	[Fact]
	public void Registry_WithAnotherSourceOfTheSameName_KeepsTheFirst()
	{
		SampleParts sample = new();
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(sample).ConfigureState(static state => state.AddInventorySource(new NamedSource("loopback")));
		using ServiceProvider provider = services.BuildServiceProvider();

		IDeviceInventorySource kept = Assert.Single(provider.GetRequiredService<InventorySourceRegistry>().All);

		Assert.IsNotType<NamedSource>(kept);
	}

	/// <summary>A source of a host that has the same name as the one of the sample; it lists nothing.</summary>
	/// <param name="name">The name of the source.</param>
	private sealed class NamedSource(string name) : IDeviceInventorySource
	{
		public string Name => name;

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.CompletedTask;
			cancellationToken.ThrowIfCancellationRequested();
			yield break;
		}
	}
}
