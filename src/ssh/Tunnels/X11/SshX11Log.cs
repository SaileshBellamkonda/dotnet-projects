// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>The log records of X11 forwarding. No record holds a cookie or any byte that was forwarded.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static partial class SshX11Log
{
	[LocalizedLoggerMessage(17200, LogLevel.Warning, "An X program was closed, because it did not show the cookie of a forwarding in time.")]
	public static partial void ProgramRefused(ILogger? logger);

	[LocalizedLoggerMessage(17201, LogLevel.Debug, "An X program was connected to the display.")]
	public static partial void ProgramConnected(ILogger? logger);

	[LocalizedLoggerMessage(17202, LogLevel.Warning, "An X program was closed, because the display could not be reached: {ErrorType}.")]
	public static partial void DisplayNotReached(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(17203, LogLevel.Debug, "A server listens for the X programs of a session.")]
	public static partial void Listening(ILogger? logger);

	[LocalizedLoggerMessage(17204, LogLevel.Warning, "A server could not listen for X programs: {ErrorType}.")]
	public static partial void ListeningFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(17205, LogLevel.Debug, "A channel of an X program ended with {ErrorType}.")]
	public static partial void ChannelEnded(ILogger? logger, string errorType);
}
