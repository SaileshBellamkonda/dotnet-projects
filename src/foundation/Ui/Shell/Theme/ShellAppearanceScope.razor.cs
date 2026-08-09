// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ui.Shell.Theme;

/// <content>
/// The log messages. They are here because the generator that writes them does not see the code of a component file.
/// </content>
public partial class ShellAppearanceScope
{
	[LoggerMessage(LogLevel.Warning, "The stored appearance could not be read, so the page keeps the one it was rendered with.")]
	private static partial void LogStoreReadFailed(ILogger logger, Exception exception);

	[LoggerMessage(LogLevel.Warning, "The appearance could not be stored, so it holds for this page only.")]
	private static partial void LogStoreWriteFailed(ILogger logger, Exception exception);
}
