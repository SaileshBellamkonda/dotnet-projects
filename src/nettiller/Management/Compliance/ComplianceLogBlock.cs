// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// The log-event block of the compliance package (event ids 13200 to 13299).
/// </summary>
/// <remarks>
/// The block lies in the range that NetTiller.Core sets aside for the management packages. The package declares it, and its tests ask
/// <see cref="LogEventBlocks.Check(string, LogEventRange)"/> whether it is free; the package never asks at run time. An id is never reused and never moves; a new
/// message takes the next free id.
/// </remarks>
internal static class ComplianceLogBlock
{
	/// <summary>The owner of the block: the full name of this assembly.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Management.Compliance";

	/// <summary>The first id of the block.</summary>
	internal const int FIRST = 13200;

	/// <summary>The last id of the block.</summary>
	internal const int LAST = 13299;

	/// <summary>The id of the message that the file sink wrote a report.</summary>
	internal const int REPORT_WRITTEN = 13200;

	/// <summary>Gets the block of the package: the area that names it and the ids that it owns.</summary>
	/// <value>The block that the package declares.</value>
	internal static LogEventRange Block { get; } = new("Configuration compliance", FIRST, LAST);
}
