// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// The log-event block of the Fortinet package (event ids 14100 to 14199).
/// </summary>
/// <remarks>
/// <para>
/// The event ids 14100 to 14199 are the block that this package reserves for itself (<see cref="Block"/>), in the range that NetTiller.Core sets aside for the first-party packages that have no row of their own. The tests of the package
/// ask <see cref="LogEventBlocks.Check(string, LogEventRange)"/> whether the block is free and check every id of the log messages against it; the package never asks at run time. The log message itself is declared in the
/// class that writes it (<see cref="FortinetDriver"/>), and uses the constant below.
/// </para>
/// <para>
/// An id is never reused and never moves; a new message takes the next free id. The message is written at the Debug level when a best-effort step of the driver fails and its failure is ignored, and it names neither a device, a host, a credential, a command
/// nor the text of the failure: only the platform name and the type of the exception.
/// </para>
/// </remarks>
internal static class FortinetLogBlock
{
	/// <summary>The owner of the block: the full name of this assembly, as the owner of every verb of the package is.</summary>
	internal const string OWNER = FortinetDriverExtensions.OWNER;

	/// <summary>The first id of the block that this package reserves.</summary>
	internal const int FIRST = 14100;

	/// <summary>The last id of the block that this package reserves.</summary>
	internal const int LAST = 14199;

	/// <summary>The id of the message that tells a best-effort step of the driver failed and was ignored.</summary>
	internal const int IGNORED_FAILURE = 14100;

	/// <summary>Gets the block of the package: the area that names it and the ids that it owns.</summary>
	/// <value>The block that the package reserves with <see cref="LogEventBlocks.Check(string, LogEventRange)"/>.</value>
	internal static LogEventRange Block { get; } = new("Drivers (Fortinet)", FIRST, LAST);
}
