// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// The log messages of the SFTP server. None carries a path, a name the client sent or the message of an exception, which
/// can hold a path of the host.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshSftpServerLog
{
	// A client can bring these two about as often as it likes, so they are not louder than this.
	[LocalizedLoggerMessage(18700, LogLevel.Debug, "An SFTP request failed. Error type: {ErrorType}.")]
	public static partial void RequestFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18701, LogLevel.Debug, "An SFTP session ended. Error type: {ErrorType}.")]
	public static partial void SessionBroken(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18702, LogLevel.Warning, "The file system of an SFTP session failed unexpectedly. Error type: {ErrorType}.")]
	public static partial void FileSystemFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18703, LogLevel.Warning, "A path policy failed, so the request was denied. Error type: {ErrorType}.")]
	public static partial void PolicyFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18704, LogLevel.Warning, "An SFTP extension replied with a packet type that is not its own.")]
	public static partial void ReplyRefused(ILogger? logger);

	[LocalizedLoggerMessage(18705, LogLevel.Debug, "A temporary SFTP folder was not removed whole. Error type: {ErrorType}.")]
	public static partial void TemporaryFolderKept(ILogger? logger, string errorType);
}
