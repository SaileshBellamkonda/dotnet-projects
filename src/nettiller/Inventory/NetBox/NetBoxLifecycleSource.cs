// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;

using GoldBull.NetTiller.Inventory.Lifecycle;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The hardware end-of-support dates that the netbox-lifecycle plugin of a NetBox server holds.
/// </summary>
/// <remarks>
/// <para>
/// A listing reads every page before the first record. The records of device types are listed, with manufacturer, model and part number of the device type; those of module types are
/// passed over. A record that cannot be used is reported as a skipped row, and a page that cannot be read fails the whole listing. The end of life dates of NetBox itself are not read.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NetBoxLifecycleSource : IDetailedDeviceLifecycleSource, IDisposable
{
	private const string LIFECYCLE_PATH = "api/plugins/lifecycle/hardwarelifecycle/";

	private const string LIFECYCLE_FIELDS = "fields=id,assigned_object_type,assigned_object_id,end_of_sale,end_of_maintenance,end_of_security,end_of_support,documentation";

	private const string NO_PLUGIN_MESSAGE =
		"The NetBox server holds no lifecycle data: the netbox-lifecycle plugin is not installed, or BaseAddress does not name the server.";

	private readonly NetBoxCollectionReader _reader;

	private readonly ILogger _logger;

	/// <summary>Initializes a new instance of the <see cref="NetBoxLifecycleSource"/> class.</summary>
	/// <param name="options">The options of the server.</param>
	/// <param name="timeProvider">The clock of timeouts and retries; the system clock when <see langword="null"/>.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">A setting of the options is wrong.</exception>
	public NetBoxLifecycleSource(IOptions<NetBoxLifecycleOptions> options, TimeProvider? timeProvider = null, ILogger<NetBoxLifecycleSource>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		NetBoxLifecycleOptions checkedOptions = new InventoryServerOptionsValidator<NetBoxLifecycleOptions>().Checked(options.Value);
		Name = checkedOptions.Name;
		_logger = (ILogger?)logger ?? NullLogger.Instance;
		_reader = new NetBoxCollectionReader(checkedOptions, checkedOptions.Handler, timeProvider);
	}

	/// <summary>Initializes a new instance of the <see cref="NetBoxLifecycleSource"/> class over a handler of the caller, for the tests.</summary>
	/// <param name="options">The options of the server.</param>
	/// <param name="handler">What answers the requests.</param>
	/// <param name="timeProvider">The clock of timeouts and retries.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	internal NetBoxLifecycleSource(NetBoxLifecycleOptions options, HttpMessageHandler handler, TimeProvider? timeProvider = null, ILogger<NetBoxLifecycleSource>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(handler);

		Name = new InventoryServerOptionsValidator<NetBoxLifecycleOptions>().Checked(options).Name;
		_logger = (ILogger?)logger ?? NullLogger.Instance;
		_reader = new NetBoxCollectionReader(options, handler, timeProvider);
	}

	/// <inheritdoc/>
	public string Name { get; }

	/// <inheritdoc/>
	public async Task<LifecycleListing> ListDetailedAsync(CancellationToken cancellationToken)
	{
		(IReadOnlyList<JsonElement> records, IReadOnlyList<JsonElement> deviceTypes) = await _reader.ReadWithinListTimeoutAsync(ReadCollectionsAsync, cancellationToken).ConfigureAwait(false);
		LifecycleListing listing = NetBoxLifecycleRecords.Map(Name, records, deviceTypes);

		if (listing.SkippedRows.Count > 0)
		{
			NetBoxLog.LifecycleRecordsSkipped(_logger, Name, listing.SkippedRows.Count);
		}

		return listing;
	}

	/// <inheritdoc/>
	public async IAsyncEnumerable<DeviceLifecycleRecord> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		LifecycleListing listing = await ListDetailedAsync(cancellationToken).ConfigureAwait(false);
		foreach (DeviceLifecycleRecord record in listing.Records)
		{
			yield return record;
		}
	}

	/// <inheritdoc/>
	public void Dispose() => _reader.Dispose();

	private async Task<(IReadOnlyList<JsonElement> Records, IReadOnlyList<JsonElement> DeviceTypes)> ReadCollectionsAsync(CancellationToken cancellationToken)
	{
		IReadOnlyList<JsonElement> records;
		try
		{
			records = await _reader.ReadAllAsync(LIFECYCLE_PATH, LIFECYCLE_FIELDS, cancellationToken).ConfigureAwait(false);
		}
		catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
		{
			throw new HttpRequestException(NO_PLUGIN_MESSAGE, null, HttpStatusCode.NotFound);
		}

		return (records, await _reader.ReadAllAsync(NetBoxDeviceTypes.PATH, NetBoxDeviceTypes.FIELDS, cancellationToken).ConfigureAwait(false));
	}
}
