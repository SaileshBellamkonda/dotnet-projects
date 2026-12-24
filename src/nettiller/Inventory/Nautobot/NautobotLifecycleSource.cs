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

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// The hardware end-of-support dates that the Device Lifecycle app of a Nautobot server holds.
/// </summary>
/// <remarks>
/// <para>
/// A listing reads every page before the first record. The hardware notices of device types are listed, with manufacturer, model and part number of the device type; those of inventory
/// items are passed over. A notice that cannot be used is reported as a skipped row, and a page that cannot be read fails the whole listing.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NautobotLifecycleSource : IDetailedDeviceLifecycleSource, IDisposable
{
	private const string LIFECYCLE_PATH = "api/plugins/nautobot-device-lifecycle-mgmt/hardware/";

	// The app sorts its notices by dates that many of them share. Sorted by id, a notice keeps its page while the pages are read.
	private const string LIFECYCLE_QUERY = "sort=id";

	private const string NO_APP_MESSAGE =
		"The Nautobot server holds no lifecycle data: the nautobot-device-lifecycle-mgmt plugin is not installed, or BaseAddress does not name the server.";

	private readonly InventoryRestReader _reader;

	private readonly int _pageSize;

	private readonly ILogger _logger;

	/// <summary>Initializes a new instance of the <see cref="NautobotLifecycleSource"/> class.</summary>
	/// <param name="options">The options of the server.</param>
	/// <param name="timeProvider">The clock of timeouts and retries; the system clock when <see langword="null"/>.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">A setting of the options is wrong.</exception>
	public NautobotLifecycleSource(IOptions<NautobotLifecycleOptions> options, TimeProvider? timeProvider = null, ILogger<NautobotLifecycleSource>? logger = null)
		: this((options ?? throw new ArgumentNullException(nameof(options))).Value, options.Value.Handler, timeProvider, logger)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="NautobotLifecycleSource"/> class over a handler of the caller, for the tests.</summary>
	/// <param name="options">The options of the server.</param>
	/// <param name="handler">What answers the requests, or <see langword="null"/> for the handler of the shared reader.</param>
	/// <param name="timeProvider">The clock of timeouts and retries.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	internal NautobotLifecycleSource(NautobotLifecycleOptions options, HttpMessageHandler? handler, TimeProvider? timeProvider = null, ILogger<NautobotLifecycleSource>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		Name = new InventoryServerOptionsValidator<NautobotLifecycleOptions>().Checked(options).Name;
		_pageSize = options.PageSize;
		_logger = (ILogger?)logger ?? NullLogger.Instance;
		_reader = new InventoryRestReader(options.ToRestOptions(static token => "Token " + token), handler, timeProvider);
	}

	/// <inheritdoc/>
	public string Name { get; }

	/// <inheritdoc/>
	public async Task<LifecycleListing> ListDetailedAsync(CancellationToken cancellationToken)
	{
		(IReadOnlyList<JsonElement> records, IReadOnlyList<JsonElement> deviceTypes) = await _reader
			.ReadWithinListTimeoutAsync<(IReadOnlyList<JsonElement>, IReadOnlyList<JsonElement>)>(ReadCollectionsAsync, cancellationToken)
			.ConfigureAwait(false);
		LifecycleListing listing = NautobotLifecycleRecords.Map(Name, records, deviceTypes);

		if (listing.SkippedRows.Count > 0)
		{
			NautobotLog.LifecycleRecordsSkipped(_logger, Name, listing.SkippedRows.Count);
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

	private async Task<(IReadOnlyList<JsonElement>, IReadOnlyList<JsonElement>)> ReadCollectionsAsync(CancellationToken cancellationToken)
	{
		IReadOnlyList<JsonElement> records;
		try
		{
			records = await ReadAllAsync(LIFECYCLE_PATH, LIFECYCLE_QUERY, cancellationToken).ConfigureAwait(false);
		}
		catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
		{
			throw new HttpRequestException(NO_APP_MESSAGE, null, HttpStatusCode.NotFound);
		}

		return (records, await ReadAllAsync(NautobotDeviceTypes.PATH, NautobotDeviceTypes.QUERY, cancellationToken).ConfigureAwait(false));
	}

	private Task<IReadOnlyList<JsonElement>> ReadAllAsync(string path, string query, CancellationToken cancellationToken) =>
		_reader.ReadAllByOffsetAsync(path, query, _pageSize, NautobotDevices.IdOf, cancellationToken);
}
