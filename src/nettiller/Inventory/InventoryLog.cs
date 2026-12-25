// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Log messages of the inventory package (event ids 15000 to 15099).
/// </summary>
/// <remarks>
/// <para>
/// The event ids 15000 to 15099 are the block that this package reserves for itself (<see cref="Block"/>), in the range that NetTiller.Core sets aside for the first-party packages that have no row of their own. The tests
/// of the package ask <see cref="LogEventBlocks.Check(string, LogEventRange)"/> whether the block is free and check every id of the log messages against it.
/// </para>
/// <para>The templates are fixed and carry names of sources only: never a device, an address, a credential or the text of a failure.</para>
/// </remarks>
internal static partial class InventoryLog
{
	/// <summary>The owner of the block: the full name of this assembly, as the owner of every verb of the package is.</summary>
	internal const string OWNER = LifecycleSourceBuilderExtensions.OWNER;

	/// <summary>The first id of the block that this package reserves.</summary>
	internal const int FIRST = 15000;

	/// <summary>The last id of the block that this package reserves.</summary>
	internal const int LAST = 15099;

	/// <summary>The id of the message that tells a composite source left a source out because it could not list.</summary>
	internal const int SOURCE_SKIPPED = 15000;

	/// <summary>The id of the message that tells a cached source serves an old listing because it could not read a new one.</summary>
	internal const int LISTING_STALE = 15001;

	/// <summary>Gets the block of the package: the area that names it and the ids that it owns.</summary>
	/// <value>The block that the package reserves with <see cref="LogEventBlocks.Check(string, LogEventRange)"/>.</value>
	internal static LogEventRange Block { get; } = new("Inventory (composite and cached sources)", FIRST, LAST);

	/// <summary>Logs that a source of a composite could not list and that the listing is made of the others.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="source">The name of the source.</param>
	[LoggerMessage(EventId = SOURCE_SKIPPED, EventName = "InventorySourceSkipped", Level = LogLevel.Warning, Message = "The inventory source {Source} could not list and was left out of the listing.")]
	internal static partial void SourceSkipped(ILogger logger, string source);

	/// <summary>Logs that a cached source could not read its source again and serves the listing it kept.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="source">The name of the source.</param>
	[LoggerMessage(EventId = LISTING_STALE, EventName = "InventoryListingStale", Level = LogLevel.Warning, Message = "The inventory source {Source} could not be read again, so the last listing is served as stale.")]
	internal static partial void ListingStale(ILogger logger, string source);
}
