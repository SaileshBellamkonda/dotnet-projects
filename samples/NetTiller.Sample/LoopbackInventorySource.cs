// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The inventory source of the sample: a list of one device, the loopback device, so that a host can turn the inventory into targets without a file or a database.
/// </summary>
/// <remarks>
/// <para>
/// An inventory source names itself and lists entries; the registry (<see cref="InventorySourceRegistry"/>) holds the sources of a host in registration order and keeps the first of two with the same name. The sample adds the
/// source by type with <see cref="NetTillerStateBuilderExtensions.AddInventorySource{TSource}(IStateBuilder)"/> in <see cref="SampleBuilderExtensions.AddSampleInventorySource"/>, which claims the item once, so calling the verb from a second credential domain registers the source once.
/// An entry becomes a <see cref="DeviceTarget"/> with <see cref="DeviceInventoryEntry.ToTarget"/>; the sample device has no default port, so the entry gives one.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates the source: the verb of the sample registers it by type.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed class LoopbackInventorySource : IDeviceInventorySource
{
	/// <summary>The name of the source.</summary>
	internal const string SOURCE_NAME = "loopback";

	/// <summary>The name of the one device it lists.</summary>
	internal const string DEVICE_NAME = "loopback-1";

	/// <summary>The host name of the device; the loopback device has no address, but a target needs one.</summary>
	internal const string HOST = "loopback.example.com";

	/// <summary>The port of the device; the sample is shaped like a TCP service, so a target needs a port from 1 to 65535.</summary>
	internal const int PORT = 4000;

	/// <inheritdoc/>
	public string Name => SOURCE_NAME;

	/// <inheritdoc/>
	public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		// The device is in memory, so there is nothing to wait for; a source that reads a file or a service awaits it here.
		await Task.CompletedTask.ConfigureAwait(false);

		yield return new DeviceInventoryEntry
		{
			Name = DEVICE_NAME,
			Host = HOST,
			Port = PORT,
			DeviceType = SampleNames.DEVICE_TYPE,
		};
	}
}
