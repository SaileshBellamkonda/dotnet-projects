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
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NautobotInventorySource : IDetailedDeviceInventorySource, IDisposable
{
	private const string DEVICES_PATH = "api/dcim/devices/";

	// Depth 1 gives the status, platform, location and addresses of a device with it. Devices can share a name or have none, so only the order of the ids keeps each on its page.
	private const string DEVICE_QUERY = "depth=1&sort=id";

	private const string SERVER_KIND = "nautobot";

	private readonly InventoryRestReader _reader;

	private readonly int _pageSize;

	private readonly string _deviceQuery;

	private readonly InventoryDeviceMapper _mapper;

	private readonly string? _credentialDomainField;

	private readonly IReadOnlyList<InventoryServerFilter> _serverFilters;

	private readonly ILogger _logger;

	/// <summary>Initializes a new instance of the <see cref="NautobotInventorySource"/> class.</summary>
	/// <param name="options">The options of the server.</param>
	/// <param name="timeProvider">The clock of timeouts and retries; the system clock when <see langword="null"/>.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	public NautobotInventorySource(IOptions<NautobotInventoryOptions> options, TimeProvider? timeProvider = null, ILogger<NautobotInventorySource>? logger = null)
		: this((options ?? throw new ArgumentNullException(nameof(options))).Value, options.Value.Handler, timeProvider, logger)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="NautobotInventorySource"/> class over a handler of the caller, for the tests.</summary>
	/// <param name="options">The options of the server.</param>
	/// <param name="handler">What answers the requests, or <see langword="null"/> for the network.</param>
	/// <param name="timeProvider">The clock of timeouts and retries.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	internal NautobotInventorySource(NautobotInventoryOptions options, HttpMessageHandler? handler, TimeProvider? timeProvider = null, ILogger<NautobotInventorySource>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		Name = NautobotInventoryOptionsValidator.Checked(options).Name;
		ServerIdentity = new InventoryServerIdentity(SERVER_KIND, options.BaseAddress!);
		_pageSize = options.PageSize;
		_deviceQuery = DeviceQuery(options.Filters);
		_mapper = new InventoryDeviceMapper(options, SERVER_KIND, options.Filters.Statuses);
		_credentialDomainField = options.CredentialDomainField;
		_serverFilters = [.. FiltersOf(options.Filters).SelectMany(filter => filter.Values.Select(value => new InventoryServerFilter(Name, filter.Parameter, value)))];
		_logger = (ILogger?)logger ?? NullLogger.Instance;
		_reader = new InventoryRestReader(options.ToRestOptions(static token => "Token " + token), handler, timeProvider);
	}

	/// <inheritdoc/>
	public string Name { get; }

	/// <inheritdoc/>
	public InventoryServerIdentity? ServerIdentity { get; }

	/// <inheritdoc/>
	public async Task<InventoryListing> ListDetailedAsync(CancellationToken cancellationToken)
	{
		(IReadOnlyList<JsonElement> devices, IReadOnlyList<JsonElement> deviceTypes) = await ReadCollectionsAsync(cancellationToken).ConfigureAwait(false);
		Dictionary<string, NautobotDeviceType> types = NautobotDeviceTypes.ById(deviceTypes);
		InventoryListing listing = _mapper.Map(devices.Select(device => NautobotDevices.Read(device, types, _credentialDomainField)));

		int withoutType = listing.Entries.Count(static entry => entry.DeviceType is null);
		if (withoutType > 0)
		{
			NautobotLog.DevicesWithoutType(_logger, Name, withoutType);
		}

		// A status that was left out is what the filter asks for.
		int unlisted = listing.SkippedDevices.Count(static device => device.Reason != SkippedDeviceReason.StatusExcluded);
		if (unlisted > 0)
		{
			NautobotLog.DevicesSkipped(_logger, Name, unlisted);
		}

		return listing with { ServerFilters = _serverFilters };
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
		ReadAllAsync(DEVICES_PATH, _deviceQuery, cancellationToken);

	// The collections of one listing, within one ListTimeout. A device names its manufacturer by id only, so the device types are read too.
	internal Task<(IReadOnlyList<JsonElement> Devices, IReadOnlyList<JsonElement> DeviceTypes)> ReadCollectionsAsync(CancellationToken cancellationToken) =>
		_reader.ReadWithinListTimeoutAsync<(IReadOnlyList<JsonElement>, IReadOnlyList<JsonElement>)>(
			async token => (
				await ReadDevicesAsync(token).ConfigureAwait(false),
				await ReadAllAsync(NautobotDeviceTypes.PATH, NautobotDeviceTypes.QUERY, token).ConfigureAwait(false)),
			cancellationToken);

	/// <inheritdoc/>
	public void Dispose() => _reader.Dispose();

	// The filters that the server applies, which a report names too. The status filter is not one of them.
	private static (string Parameter, IList<string> Values)[] FiltersOf(NautobotDeviceFilters filters) =>
		[("location", filters.Locations), ("role", filters.Roles), ("tags", filters.Tags), ("platform", filters.Platforms)];

	// The status filter is not sent: the mapping applies it, so that a device it leaves out is reported.
	private static string DeviceQuery(NautobotDeviceFilters filters)
	{
		StringBuilder query = new(DEVICE_QUERY);
		foreach ((string parameter, IList<string> values) in FiltersOf(filters))
		{
			foreach (string value in values)
			{
				_ = query.Append('&').Append(parameter).Append('=').Append(Uri.EscapeDataString(value));
			}
		}

		return query.ToString();
	}

	private Task<IReadOnlyList<JsonElement>> ReadAllAsync(string path, string query, CancellationToken cancellationToken) =>
		_reader.ReadAllByOffsetAsync(path, query, _pageSize, NautobotDevices.IdOf, cancellationToken);
}
