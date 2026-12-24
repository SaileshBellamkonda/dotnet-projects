// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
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

	private const string DEVICE_TYPES_PATH = "api/dcim/device-types/";

	// The device listing names no part number, so the types are read and joined by id.
	private const string DEVICE_TYPE_FIELDS = "fields=id,manufacturer,model,part_number";

	private const string SERVER_KIND = "netbox";

	private readonly NetBoxCollectionReader _reader;

	private readonly string _deviceQuery;

	private readonly NetBoxDeviceMapper _mapper;

	private readonly IReadOnlyList<InventoryServerFilter> _serverFilters;

	private readonly ILogger _logger;

	private readonly TimeProvider _time;

	private readonly TimeSpan _listTimeout;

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
		_mapper = new NetBoxDeviceMapper(checkedOptions);
		_serverFilters = ServerFiltersOf(checkedOptions);
		ServerIdentity = new InventoryServerIdentity(SERVER_KIND, checkedOptions.BaseAddress!);
		_logger = (ILogger?)logger ?? NullLogger.Instance;
		_time = timeProvider ?? TimeProvider.System;
		_listTimeout = checkedOptions.ListTimeout;
		_reader = new NetBoxCollectionReader(checkedOptions, checkedOptions.Handler, timeProvider);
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
		_mapper = new NetBoxDeviceMapper(options);
		_serverFilters = ServerFiltersOf(options);
		ServerIdentity = new InventoryServerIdentity(SERVER_KIND, options.BaseAddress!);
		_logger = (ILogger?)logger ?? NullLogger.Instance;
		_time = timeProvider ?? TimeProvider.System;
		_listTimeout = options.ListTimeout;
		_reader = new NetBoxCollectionReader(options, handler, timeProvider);
	}

	/// <inheritdoc/>
	public string Name { get; }

	/// <inheritdoc/>
	public InventoryServerIdentity? ServerIdentity { get; }

	/// <inheritdoc/>
	public async Task<InventoryListing> ListDetailedAsync(CancellationToken cancellationToken)
	{
		(IReadOnlyList<JsonElement> devices, IReadOnlyList<JsonElement> deviceTypes) = await ReadListingAsync(cancellationToken).ConfigureAwait(false);
		(List<DeviceInventoryEntry> entries, List<SkippedDevice> skipped) = _mapper.Map(devices, deviceTypes);

		int withoutType = entries.Count(static entry => entry.DeviceType is null);
		if (withoutType > 0)
		{
			NetBoxLog.DevicesWithoutType(_logger, Name, withoutType);
		}

		// A status that was left out is what the filter asks for.
		int unlisted = skipped.Count(static device => device.Reason != SkippedDeviceReason.StatusExcluded);
		if (unlisted > 0)
		{
			NetBoxLog.DevicesSkipped(_logger, Name, unlisted);
		}

		return new InventoryListing { Entries = entries, SkippedDevices = skipped, ServerFilters = _serverFilters };
	}

	/// <inheritdoc/>
	public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		InventoryListing listing = await ListDetailedAsync(cancellationToken).ConfigureAwait(false);
		foreach (DeviceInventoryEntry entry in listing.Entries)
		{
			yield return entry;
		}
	}

	// Every item of the device collection, as the server sent it, so that one that cannot be read stays one item.
	internal Task<IReadOnlyList<JsonElement>> ReadDevicesAsync(CancellationToken cancellationToken) =>
		_reader.ReadAllAsync(DEVICES_PATH, _deviceQuery, cancellationToken);

	/// <inheritdoc/>
	public void Dispose() => _reader.Dispose();

	// The reader holds each collection to ListTimeout; a listing reads two, so the limit is set over both as well.
	private async Task<(IReadOnlyList<JsonElement> Devices, IReadOnlyList<JsonElement> DeviceTypes)> ReadListingAsync(CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = new(_listTimeout, _time);
		using CancellationTokenSource listing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
		try
		{
			IReadOnlyList<JsonElement> devices = await ReadDevicesAsync(listing.Token).ConfigureAwait(false);
			return (devices, await _reader.ReadAllAsync(DEVICE_TYPES_PATH, DEVICE_TYPE_FIELDS, listing.Token).ConfigureAwait(false));
		}
		catch (OperationCanceledException)
		{
			// The caller's cancellation carries the caller's token.
			cancellationToken.ThrowIfCancellationRequested();
			if (limit.IsCancellationRequested)
			{
				throw new TimeoutException("The NetBox server did not list in time.");
			}

			throw;
		}
	}

	// The filters that the server applies, for a report to name. The status filter is not one of them.
	private static InventoryServerFilter[] ServerFiltersOf(NetBoxInventoryOptions options) =>
		[.. FiltersOf(options.Filters).SelectMany(filter => filter.Values.Select(value => new InventoryServerFilter(options.Name, filter.Parameter, value)))];

	private static (string Parameter, IList<string> Values)[] FiltersOf(NetBoxDeviceFilters filters) =>
		[("site", filters.Sites), ("role", filters.Roles), ("tag", filters.Tags), ("platform", filters.Platforms)];

	// The status filter is not sent: the mapping applies it, so that a device it leaves out is reported.
	private static string DeviceQuery(NetBoxDeviceFilters filters)
	{
		StringBuilder query = new(DEVICE_FIELDS);
		foreach ((string parameter, IList<string> values) in FiltersOf(filters))
		{
			foreach (string value in values)
			{
				_ = query.Append('&').Append(parameter).Append('=').Append(Uri.EscapeDataString(value));
			}
		}

		return query.ToString();
	}
}
