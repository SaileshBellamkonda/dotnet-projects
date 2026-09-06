// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Source-generated log messages of the file transfer.
/// </summary>
/// <remarks>
/// Messages carry the device type and a bounded outcome, or the endpoint of the device and a configured limit. They never carry a local or remote path, a command, device output, or credentials. The event ids
/// are the block 4000 to 4999 of <see cref="NetTillerLogEvents"/>; the constants of this area live here, with the messages that use them.
/// </remarks>
internal static partial class FileTransferLog
{
	/// <summary>The event id of <see cref="PermissionsNotCopied"/>.</summary>
	internal const int PERMISSIONS_NOT_COPIED = 4000;

	/// <summary>The event id of <see cref="SecondConnectionNotCounted"/>.</summary>
	internal const int SECOND_CONNECTION_NOT_COUNTED = 4001;

	/// <summary>The event id of <see cref="SecondSessionFallback"/>.</summary>
	internal const int SECOND_SESSION_FALLBACK = 4002;

	/// <summary>Logs that the permissions of a replaced file could not be carried over to the file that replaced it.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="deviceType">The device type of the transfer, bounded to the registered ones.</param>
	/// <param name="outcome">What became of the permissions.</param>
	[LoggerMessage(PERMISSIONS_NOT_COPIED, LogLevel.Warning, "The permissions of the replaced file were not copied to the uploaded file. DeviceType={DeviceType}, Outcome={Outcome}.", EventName = "FilePermissionsNotCopied")]
	internal static partial void PermissionsNotCopied(ILogger logger, string deviceType, StagedFilePermissions outcome);

	/// <summary>Logs that a transfer runs with fewer slots of the per-device limit than the connections it holds, because the limit is smaller.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="limit">The configured <see cref="NetTillerOptions.MaxConcurrentSessionsPerDevice"/>.</param>
	[LoggerMessage(SECOND_CONNECTION_NOT_COUNTED, LogLevel.Debug, "A file transfer holds two connections to the device (the shell and the file connection) but MaxConcurrentSessionsPerDevice is {Limit}: the second connection is not counted. Host={Host}, Port={Port}.", EventName = "FileSecondConnectionNotCounted")]
	internal static partial void SecondConnectionNotCounted(ILogger logger, string host, int port, int limit);

	/// <summary>Logs that a transfer opened a second full session for its file channel, because the session factory in use cannot open a connection without a shell.</summary>
	/// <param name="logger">The logger.</param>
	/// <remarks>
	/// The message is fixed and names neither a device nor a path: the client logs it once, so it is a note about the configuration, not about one transfer. A device that accepts one channel per connection
	/// can refuse the file channel on a connection whose shell holds the only channel, which is the defect the connection without a shell prevents.
	/// </remarks>
	[LoggerMessage(SECOND_SESSION_FALLBACK, LogLevel.Warning, "A file transfer opened a second full session for its file channel, because the session factory in use cannot open a connection without a shell. A device that accepts one channel per connection can refuse the file channel on it. Use the default session factory for such devices. This is logged once per client.", EventName = "FileSecondSessionFallback")]
	internal static partial void SecondSessionFallback(ILogger logger);
}
