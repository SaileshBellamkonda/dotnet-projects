// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>The log message of the terminal handlers, whose event id is of the block of the server.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshTerminalLog
{
	[LocalizedLoggerMessage(18250, LogLevel.Error, "A session program could not be started from {Path}. Error type: {ErrorType}, system error {Error}.")]
	public static partial void NotStarted(ILogger? logger, string path, string errorType, int error);
}
