// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// The log-event block of the Acme package, a stand-in for a package outside NetTiller, and the log methods that use it: the package names its block (an area, the first and the last id) and its owner as constants, and every id of its
/// <see cref="LoggerMessageAttribute"/> methods lies inside the block.
/// </summary>
/// <remarks>
/// <para>
/// A package author copies this shape. The block is the one that was set aside for the package; the package asks <see cref="LogEventBlocks.Check(string, LogEventRange)"/> whether it is free, and its own test checks the ids of its log methods against it
/// (<see cref="AcmeLogBlockTests"/>). The owner is the constant that every verb of the package passes as its owner.
/// </para>
/// <para>
/// The test packages use the region from 19000 to 19999 (this package the first hundred ids), a first-party package a block below 19000, and a package of a third party a block from 20000.
/// </para>
/// </remarks>
internal static partial class AcmeLogBlock
{
	/// <summary>The owner of the block: the full name of this assembly, as the owner of every verb of the package is.</summary>
	internal const string OWNER = AcmeVerbs.OWNER;

	/// <summary>The first id of the block.</summary>
	internal const int FIRST = 19000;

	/// <summary>The last id of the block.</summary>
	internal const int LAST = 19099;

	/// <summary>The id of the message that tells a widget was shown.</summary>
	internal const int WIDGET_SHOWN = 19000;

	/// <summary>The id of the message that tells a widget was refused.</summary>
	internal const int WIDGET_REFUSED = 19001;

	/// <summary>Gets the block of the package: the area that names it and the ids that it owns.</summary>
	/// <value>The block that the package reserves.</value>
	internal static LogEventRange Block { get; } = new("Acme (stand-in package)", FIRST, LAST);

	/// <summary>A widget was shown.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="count">How many widgets were shown.</param>
	[LoggerMessage(EventId = WIDGET_SHOWN, EventName = "AcmeWidgetShown", Level = LogLevel.Debug, Message = "The Acme widget was shown. Count={Count}.")]
	internal static partial void WidgetShown(ILogger logger, int count);

	/// <summary>A widget was refused.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="outcome">Why it was refused, as one of the words that the package keeps.</param>
	[LoggerMessage(EventId = WIDGET_REFUSED, EventName = "AcmeWidgetRefused", Level = LogLevel.Warning, Message = "The Acme widget was refused. Outcome={Outcome}.")]
	internal static partial void WidgetRefused(ILogger logger, string outcome);
}
