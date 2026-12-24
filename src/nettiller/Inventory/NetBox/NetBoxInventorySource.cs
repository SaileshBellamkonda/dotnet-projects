// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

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
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NetBoxInventorySource : IDetailedDeviceInventorySource, IDisposable
{
	private const string DEVICES_PATH = "api/dcim/devices/";

	// The members that NetBoxDevice declares.
	private const string DEVICE_FIELDS = "fields=id,name,status,device_type,role,platform,site,primary_ip4,primary_ip6,serial,tags,custom_fields";

	private readonly NetBoxCollectionReader _reader;

	private readonly string _deviceQuery;

	/// <summary>Initializes a new instance of the <see cref="NetBoxInventorySource"/> class.</summary>
	/// <param name="options">The options of the server.</param>
	/// <param name="timeProvider">The clock of timeouts and retries; the system clock when <see langword="null"/>.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	public NetBoxInventorySource(IOptions<NetBoxInventoryOptions> options, TimeProvider? timeProvider = null, ILogger<NetBoxInventorySource>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		NetBoxInventoryOptions checkedOptions = NetBoxInventoryOptionsValidator.Checked(options.Value);
		Name = checkedOptions.Name;
		_deviceQuery = DeviceQuery(checkedOptions.Filters);
		_reader = new NetBoxCollectionReader(checkedOptions, handler: null, timeProvider);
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
		_deviceQuery = DeviceQuery(options.Filters);
		_reader = new NetBoxCollectionReader(options, handler, timeProvider);
	}

	/// <inheritdoc/>
	public string Name { get; }

	/// <inheritdoc/>
	public InventoryServerIdentity? ServerIdentity { get; }

	/// <inheritdoc/>
	public Task<InventoryListing> ListDetailedAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

	/// <inheritdoc/>
	public IAsyncEnumerable<DeviceInventoryEntry> ListAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

	// Every item of the device collection, as the server sent it, so that one that cannot be read stays one item.
	internal Task<IReadOnlyList<JsonElement>> ReadDevicesAsync(CancellationToken cancellationToken) =>
		_reader.ReadAllAsync(DEVICES_PATH, _deviceQuery, cancellationToken);

	/// <inheritdoc/>
	public void Dispose() => _reader.Dispose();

	// The status filter is not sent: the mapping applies it, so that a device it leaves out is reported.
	private static string DeviceQuery(NetBoxDeviceFilters filters)
	{
		StringBuilder query = new(DEVICE_FIELDS);
		foreach ((string parameter, IList<string> values) in (ReadOnlySpan<(string, IList<string>)>)
			[("site", filters.Sites), ("role", filters.Roles), ("tag", filters.Tags), ("platform", filters.Platforms)])
		{
			foreach (string value in values)
			{
				_ = query.Append('&').Append(parameter).Append('=').Append(Uri.EscapeDataString(value));
			}
		}

		return query.ToString();
	}
}
