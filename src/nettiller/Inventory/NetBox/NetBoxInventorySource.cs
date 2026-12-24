// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The devices of a NetBox server as an inventory.
/// </summary>
/// <remarks>
/// <para>
/// A listing reads every page before the first entry. A device that cannot become an entry is skipped and reported with its reason, and a page that cannot be read fails the whole listing.
/// The key of a device is <c>netbox:&lt;source name&gt;:&lt;id&gt;</c>.
/// </para>
/// </remarks>
public sealed class NetBoxInventorySource : IDetailedDeviceInventorySource, IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="NetBoxInventorySource"/> class.</summary>
	/// <param name="options">The options of the server.</param>
	/// <param name="timeProvider">The clock of timeouts and retries; the system clock when <see langword="null"/>.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	public NetBoxInventorySource(IOptions<NetBoxInventoryOptions> options, TimeProvider? timeProvider = null, ILogger<NetBoxInventorySource>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		Name = NetBoxInventoryOptionsValidator.Checked(options.Value).Name;
	}

	/// <summary>Initializes a new instance of the <see cref="NetBoxInventorySource"/> class over a handler of the caller, for the tests.</summary>
	/// <param name="options">The options of the server.</param>
	/// <param name="handler">What answers the requests.</param>
	/// <param name="timeProvider">The clock of timeouts and retries.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	internal NetBoxInventorySource(NetBoxInventoryOptions options, HttpMessageHandler handler, TimeProvider? timeProvider = null, ILogger<NetBoxInventorySource>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(handler);

		Name = NetBoxInventoryOptionsValidator.Checked(options).Name;
	}

	/// <inheritdoc/>
	public string Name { get; }

	/// <inheritdoc/>
	public InventoryServerIdentity? ServerIdentity { get; }

	/// <inheritdoc/>
	public Task<InventoryListing> ListDetailedAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

	/// <inheritdoc/>
	public IAsyncEnumerable<DeviceInventoryEntry> ListAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

	/// <inheritdoc/>
	public void Dispose()
	{
	}
}
