// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// The devices of a Nautobot server as an inventory.
/// </summary>
/// <remarks>
/// <para>
/// A listing reads every page before the first entry. A device that cannot become an entry is skipped and reported with its reason, and a page that cannot be read fails the whole listing.
/// The key of a device is <c>nautobot:&lt;source name&gt;:&lt;id&gt;</c>.
/// </para>
/// </remarks>
public sealed class NautobotInventorySource : IDetailedDeviceInventorySource, IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="NautobotInventorySource"/> class.</summary>
	/// <param name="options">The options of the server.</param>
	/// <param name="timeProvider">The clock of timeouts and retries; the system clock when <see langword="null"/>.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	public NautobotInventorySource(IOptions<NautobotInventoryOptions> options, TimeProvider? timeProvider = null, ILogger<NautobotInventorySource>? logger = null) => throw new NotImplementedException();

	/// <summary>Initializes a new instance of the <see cref="NautobotInventorySource"/> class over a handler of the caller, for the tests.</summary>
	/// <param name="options">The options of the server.</param>
	/// <param name="handler">What answers the requests.</param>
	/// <param name="timeProvider">The clock of timeouts and retries.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	internal NautobotInventorySource(NautobotInventoryOptions options, HttpMessageHandler handler, TimeProvider? timeProvider = null, ILogger<NautobotInventorySource>? logger = null) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string Name { get; } = string.Empty;

	/// <inheritdoc/>
	public InventoryServerIdentity? ServerIdentity { get; }

	/// <inheritdoc/>
	public Task<InventoryListing> ListDetailedAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

	/// <inheritdoc/>
	public IAsyncEnumerable<DeviceInventoryEntry> ListAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

	// Every item of the device collection, as the server sent it, so that one that cannot be read stays one item.
	internal Task<IReadOnlyList<JsonElement>> ReadDevicesAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

	/// <inheritdoc/>
	public void Dispose()
	{
	}
}
