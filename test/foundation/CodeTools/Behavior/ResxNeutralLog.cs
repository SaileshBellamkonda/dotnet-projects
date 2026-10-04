// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Behavior;

/// <summary>
/// Log methods whose attributes carry no message: the neutral text of each is the entry for its resource key in
/// <c>Neutral/Texts.resx</c>, a file with an arbitrary name and no culture, and the translations are in <c>Neutral/Texts.de.resx</c>
/// and <c>Other/Whatever.fr-FR.resx</c>, so the files need not be named after anything.
/// </summary>
/// <remarks>
/// <c>Ui/Labels.resx</c>, <c>Ui/Labels.de.resx</c> and <c>Ui/More.de.resx</c> are resource files of the kind an application has for its
/// screens. They hold keys that are not the key of any method, one of them twice in two files of one culture, and the generator
/// must not say a word about them.
/// </remarks>
internal static partial class ResxNeutralLog
{
	[LocalizedLoggerMessage(LogLevel.Information)]
	public static partial void OrderShipped(ILogger logger, int orderId, string carrier);

	[LocalizedLoggerMessage(LogLevel.Warning, EventName = "StockLow")]
	public static partial void StockLow(ILogger logger, string item, int remaining);

	[LocalizedLoggerMessage(LogLevel.Information, ResourceKey = "Shared.Greeting")]
	public static partial void Greeting(ILogger logger, string name);

	[LocalizedLoggerMessage(LogLevel.Information)]
	public static partial void OrderTotal(ILogger logger, decimal total, DateTime date);

	[LocalizedLoggerMessage(LogLevel.Information)]
	public static partial void OnlyNeutral(ILogger logger, int count);

	[LocalizedLoggerMessage(LogLevel.Error)]
	public static partial void Failed(ILogger logger, string operation, Exception exception);
}
