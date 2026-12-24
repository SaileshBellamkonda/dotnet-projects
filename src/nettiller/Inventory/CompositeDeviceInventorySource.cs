// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// An inventory source that merges several sources into one list, in the order of priority in which they were given.
/// </summary>
/// <remarks>
/// <para>
/// A listing reads every source before the first entry is answered, one after the other, and asks a source that has details (<see cref="IDetailedDeviceInventorySource"/>) for them. It is then merged:
/// </para>
/// <list type="number">
/// <item><description>Entries with the same <see cref="DeviceInventoryEntry.DeviceKey"/> are one device.</description></item>
/// <item><description>
/// Entries with the same <see cref="DeviceInventoryEntry.Name"/>, ignoring case, are one device as well, unless they are two entries of one source or their sources report the same server
/// (<see cref="IDetailedDeviceInventorySource.ServerIdentity"/>): a source that lists two entries, and a server that gives two ids, mean two devices.
/// </description></item>
/// <item><description>A name that would still stand twice keeps the device of the earlier source. The other is answered as skipped with <see cref="SkippedDeviceReason.DuplicateName"/>; the listing does not fail.</description></item>
/// </list>
/// <para>
/// In a merged device the first source that fills a field wins and the attributes are combined. Attributes above <see cref="InventoryFieldRules.MAX_ATTRIBUTES"/> are dropped, custom fields first. A merge of two different
/// hosts is answered as a conflict. A device that one source skipped and another lists is not answered as skipped. What the listings of the sources report themselves is carried over.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class CompositeDeviceInventorySource : IDetailedDeviceInventorySource
{
	/// <summary>The text of the refusal of a composite without a usable source.</summary>
	internal const string NO_SOURCE_MESSAGE = "A composite inventory source needs at least one source, and none of them may be null.";

	/// <summary>The text of the refusal of two sources with one name.</summary>
	internal const string EQUAL_NAMES_MESSAGE = "Two sources of a composite inventory source have the same name. Give each source a name of its own; names are compared ignoring case.";

	/// <summary>The text of the failure of a listing that no source could contribute to.</summary>
	internal const string ALL_FAILED_MESSAGE = "No source of the composite inventory source could list.";

	private readonly IDeviceInventorySource[] _sources;

	private readonly bool _skipsFailedSources;

	private readonly ILogger _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="CompositeDeviceInventorySource"/> class.
	/// </summary>
	/// <param name="name">The name of this source.</param>
	/// <param name="sources">The sources to merge, the one with the highest priority first. They are used as instances and need no registration of their own.</param>
	/// <param name="options">The settings. They are read now; a later change has no effect.</param>
	/// <param name="logger">The logger for the warning about a source that was left out, or <see langword="null"/> to log nothing.</param>
	/// <exception cref="ArgumentNullException"><paramref name="name"/>, <paramref name="sources"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="name"/> is empty or white space, or <paramref name="sources"/> is empty, holds <see langword="null"/> or holds two sources with one name. The message does not quote a name.
	/// </exception>
	public CompositeDeviceInventorySource(string name, IEnumerable<IDeviceInventorySource> sources, CompositeInventoryOptions options, ILogger<CompositeDeviceInventorySource>? logger = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(sources);
		ArgumentNullException.ThrowIfNull(options);

		_sources = [.. sources];
		if (_sources.Length == 0 || Array.Exists(_sources, static source => source is null))
		{
			throw new ArgumentException(NO_SOURCE_MESSAGE, nameof(sources));
		}

		if (_sources.Select(static source => source.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != _sources.Length)
		{
			throw new ArgumentException(EQUAL_NAMES_MESSAGE, nameof(sources));
		}

		Name = name;
		_skipsFailedSources = options.OnSourceFailure == InventorySourceFailureMode.Skip;
		_logger = logger ?? NullLogger<CompositeDeviceInventorySource>.Instance;
	}

	/// <inheritdoc/>
	public string Name { get; }

	/// <inheritdoc/>
	/// <value>Always <see langword="null"/>: a composite does not read from one server.</value>
	public InventoryServerIdentity? ServerIdentity => null;

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">
	/// With <see cref="InventorySourceFailureMode.Skip"/>, no source could list. The inner <see cref="AggregateException"/> holds the failures in the order of the sources.
	/// </exception>
	/// <remarks>With <see cref="InventorySourceFailureMode.Fail"/> the exception of the source that failed is thrown as it is.</remarks>
	public async Task<InventoryListing> ListDetailedAsync(CancellationToken cancellationToken)
	{
		List<SourceListing> read = [];
		List<FailedInventorySource> failed = [];
		List<Exception> causes = [];
		foreach (IDeviceInventorySource source in _sources)
		{
			cancellationToken.ThrowIfCancellationRequested();
			try
			{
				read.Add(await ReadAsync(source, cancellationToken).ConfigureAwait(false));
			}
			catch (Exception exception) when (_skipsFailedSources && !cancellationToken.IsCancellationRequested)
			{
				// Only the name: the text of a failure may quote what a source holds.
				InventoryLog.SourceSkipped(_logger, source.Name);
				failed.Add(new FailedInventorySource(source.Name));
				causes.Add(exception);
			}
		}

		return read.Count > 0 ? InventoryMerge.Merge(read, failed) : throw new InvalidOperationException(ALL_FAILED_MESSAGE, new AggregateException(causes));
	}

	/// <inheritdoc/>
	public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		InventoryListing listing = await ListDetailedAsync(cancellationToken).ConfigureAwait(false);
		foreach (DeviceInventoryEntry entry in listing.Entries)
		{
			cancellationToken.ThrowIfCancellationRequested();
			yield return entry;
		}
	}

	private static async Task<SourceListing> ReadAsync(IDeviceInventorySource source, CancellationToken cancellationToken)
	{
		if (source is IDetailedDeviceInventorySource detailed)
		{
			return new SourceListing(source.Name, detailed.ServerIdentity, await detailed.ListDetailedAsync(cancellationToken).ConfigureAwait(false));
		}

		List<DeviceInventoryEntry> entries = [];
		await foreach (DeviceInventoryEntry entry in source.ListAsync(cancellationToken).ConfigureAwait(false))
		{
			entries.Add(entry);
		}

		return new SourceListing(source.Name, null, new InventoryListing { Entries = entries });
	}
}
