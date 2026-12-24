// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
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
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NautobotInventorySource : IDetailedDeviceInventorySource, IDisposable
{
	private const string DEVICES_PATH = "api/dcim/devices/";

	// Depth 1 gives the status, platform, location and addresses of a device with it.
	private const string DEVICE_QUERY = "depth=1";

	private const string SERVER_KIND = "nautobot";

	private readonly InventoryRestReader _reader;

	private readonly int _pageSize;

	private readonly string _deviceQuery;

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
		_reader = new InventoryRestReader(options.ToRestOptions(static token => "Token " + token), handler, timeProvider);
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

	// The status filter is not sent: the mapping applies it, so that a device it leaves out is reported.
	private static string DeviceQuery(NautobotDeviceFilters filters)
	{
		(string Parameter, IList<string> Values)[] sent = [("location", filters.Locations), ("role", filters.Roles), ("tags", filters.Tags), ("platform", filters.Platforms)];

		StringBuilder query = new(DEVICE_QUERY);
		foreach ((string parameter, IList<string> values) in sent)
		{
			foreach (string value in values)
			{
				_ = query.Append('&').Append(parameter).Append('=').Append(Uri.EscapeDataString(value));
			}
		}

		return query.ToString();
	}

	// The ids of Nautobot are texts; an item without one is told from no other.
	private static string? IdOf(JsonElement item) =>
		item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String ? id.GetRawText() : null;

	private Task<IReadOnlyList<JsonElement>> ReadAllAsync(string path, string query, CancellationToken cancellationToken) =>
		_reader.ReadAllByOffsetAsync(path, query, _pageSize, IdOf, cancellationToken);
}
