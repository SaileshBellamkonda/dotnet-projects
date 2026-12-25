// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Recording;

/// <summary>The log message of session recording, whose event id is of the block of the audit library.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshRecordingLog
{
	[LocalizedLoggerMessage(17650, LogLevel.Warning, "The recording directory {Directory} is open to other accounts (mode {Mode}). Its mode is left as it is.")]
	public static partial void DirectoryOpenToOthers(ILogger? logger, string directory, string mode);
}
