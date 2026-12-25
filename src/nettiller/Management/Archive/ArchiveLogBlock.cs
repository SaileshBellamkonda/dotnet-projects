// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The log-event block of the configuration archive package (event ids 13000 to 13099).
/// </summary>
/// <remarks>
/// The block lies in the range that NetTiller.Core sets aside for the management packages. The package declares it, and its tests ask
/// <see cref="LogEventBlocks.Check(string, LogEventRange)"/> whether it is free; the package never asks at run time. An id is never reused and never moves; a new
/// message takes the next free id.
/// </remarks>
internal static class ArchiveLogBlock
{
	/// <summary>The owner of the block: the full name of this assembly.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Management.Archive";

	/// <summary>The first id of the block.</summary>
	internal const int FIRST = 13000;

	/// <summary>The last id of the block.</summary>
	internal const int LAST = 13099;

	/// <summary>The id of the warning that no hash key is set.</summary>
	internal const int UNKEYED_HASH = 13000;

	/// <summary>The id of the warning that the root of a Git archive is open to more than its owner.</summary>
	internal const int BROAD_ROOT = 13001;

	/// <summary>Gets the block of the package: the area that names it and the ids that it owns.</summary>
	/// <value>The block that the package declares.</value>
	internal static LogEventRange Block { get; } = new("Configuration archive", FIRST, LAST);
}
