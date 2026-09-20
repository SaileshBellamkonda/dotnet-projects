// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The log messages of the SSH transport. Every template is fixed text; the arguments are endpoints, enumerations and counts, never credentials and never text from the device.
/// </summary>
/// <remarks>
/// <para>
/// The event ids 1100 to 1199 are the block that this package reserves for itself (<see cref="Block"/>), inside the connection thousand of the NetTiller log catalogue. The tests of the package ask <see cref="LogEventBlocks.Check(string, LogEventRange)"/> whether
/// the block is free and check every id of the log messages against it.
/// </para>
/// </remarks>
internal static partial class SshLog
{
	/// <summary>The owner of the block: the full name of this assembly, as the owner of every verb of the package is.</summary>
	internal const string OWNER = NetTillerSshBuilderExtensions.OWNER;

	/// <summary>The first id of the block that this package reserves.</summary>
	internal const int FIRST = 1100;

	/// <summary>The last id of the block that this package reserves.</summary>
	internal const int LAST = 1199;

	/// <summary>The id of the message that tells an SSH connection is being opened.</summary>
	internal const int CONNECTION_OPENING = 1100;

	/// <summary>The id of the message that tells an SSH connection was established and its shell opened.</summary>
	internal const int CONNECTION_OPENED = 1101;

	/// <summary>The id of the message that tells opening a connection failed.</summary>
	internal const int CONNECT_FAILED = 1102;

	/// <summary>The id of the message that tells a host key was accepted without verification.</summary>
	internal const int HOST_KEY_NOT_VERIFIED = 1103;

	/// <summary>The id of the message that tells a host key verification failed.</summary>
	internal const int HOST_KEY_REJECTED = 1104;

	/// <summary>The id of the message that tells the device closed the shell channel.</summary>
	internal const int SHELL_CLOSED = 1105;

	/// <summary>The id of the message that tells the connection failed after it was established and is being torn down.</summary>
	internal const int CONNECTION_LOST = 1106;

	/// <summary>The id of the message that tells the device sent more output than the session can buffer.</summary>
	internal const int OUTPUT_LIMIT_EXCEEDED = 1107;

	/// <summary>The id of the message that tells the reader thread of a closed connection did not stop in time.</summary>
	internal const int READER_NOT_STOPPED = 1108;

	/// <summary>The id of the message that tells a channel was refused because the connection has no free channel.</summary>
	internal const int CHANNEL_REFUSED = 1109;

	/// <summary>The id of the message that tells a channel was closed because the device sent more data than the channel may buffer.</summary>
	internal const int CHANNEL_OVERFLOW = 1110;

	/// <summary>Gets the block of the package: the area that names it and the ids that it owns.</summary>
	/// <value>The block that the package reserves with <see cref="LogEventBlocks.Check(string, LogEventRange)"/>.</value>
	internal static LogEventRange Block { get; } = new("Connection (SSH transport)", FIRST, LAST);

	/// <summary>Logs that an SSH connection is being opened.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="viaJumpHost">Whether the connection is tunnelled through a jump host.</param>
	[LoggerMessage(EventId = CONNECTION_OPENING, EventName = "SshConnectionOpening", Level = LogLevel.Debug, Message = "Opening SSH connection to {Host}:{Port}. ViaJumpHost={ViaJumpHost}.")]
	internal static partial void ConnectionOpening(ILogger logger, string host, int port, bool viaJumpHost);

	/// <summary>Logs that an SSH connection was established and its shell opened.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	[LoggerMessage(EventId = CONNECTION_OPENED, EventName = "SshConnectionOpened", Level = LogLevel.Debug, Message = "SSH connection to {Host}:{Port} established.")]
	internal static partial void ConnectionOpened(ILogger logger, string host, int port);

	/// <summary>Logs that opening a connection failed (the failure is thrown to the caller, which owns reporting it).</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="outcome">The type name of the NetTiller exception that was thrown.</param>
	[LoggerMessage(EventId = CONNECT_FAILED, EventName = "SshConnectFailed", Level = LogLevel.Debug, Message = "Connecting to {Host}:{Port} failed. Outcome={Outcome}.")]
	internal static partial void ConnectFailed(ILogger logger, string host, int port, string outcome);

	/// <summary>Logs that a host key was accepted without verification.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The host whose key was accepted.</param>
	/// <param name="fingerprint">The SHA-256 fingerprint of the accepted key.</param>
	[LoggerMessage(EventId = HOST_KEY_NOT_VERIFIED, EventName = "SshHostKeyNotVerified", Level = LogLevel.Warning, Message = "SSH host key for {Host} was accepted without verification. Fingerprint: SHA256:{Fingerprint}.")]
	internal static partial void HostKeyNotVerified(ILogger logger, string host, string fingerprint);

	/// <summary>Logs a host key verification failure (the rejection is thrown to the caller as a <see cref="DeviceHostKeyException"/>, which owns reporting it).</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="endpoint">The endpoint whose presented key did not match.</param>
	/// <param name="presented">The fingerprint presented by the server.</param>
	[LoggerMessage(EventId = HOST_KEY_REJECTED, EventName = "SshHostKeyRejected", Level = LogLevel.Debug, Message = "SSH host key verification failed for {Endpoint}. Presented SHA256:{Presented}.")]
	internal static partial void HostKeyRejected(ILogger logger, string endpoint, string presented);

	/// <summary>Logs that the device closed the shell channel.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	[LoggerMessage(EventId = SHELL_CLOSED, EventName = "SshShellClosed", Level = LogLevel.Debug, Message = "The shell channel of {Host}:{Port} was closed by the device.")]
	internal static partial void ShellClosed(ILogger logger, string host, int port);

	/// <summary>Logs that the connection failed after it was established and is being torn down.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="reason">The type name of the failure.</param>
	[LoggerMessage(EventId = CONNECTION_LOST, EventName = "SshConnectionLost", Level = LogLevel.Debug, Message = "The SSH connection to {Host}:{Port} failed and is being closed. Reason={Reason}.")]
	internal static partial void ConnectionLost(ILogger logger, string host, int port, string reason);

	/// <summary>Logs that the device sent more output than the session can buffer.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="limit">The limit in characters.</param>
	[LoggerMessage(EventId = OUTPUT_LIMIT_EXCEEDED, EventName = "SshOutputLimitExceeded", Level = LogLevel.Warning, Message = "The device {Host}:{Port} sent more than {Limit} characters while nobody was reading; the connection is being closed.")]
	internal static partial void OutputLimitExceeded(ILogger logger, string host, int port, int limit);

	/// <summary>Logs that the reader thread of a closed connection did not stop in time and is left behind.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="timeoutSeconds">The limit that elapsed, in seconds.</param>
	[LoggerMessage(EventId = READER_NOT_STOPPED, EventName = "SshReaderNotStopped", Level = LogLevel.Warning, Message = "The reader of the SSH connection to {Host}:{Port} did not stop within {TimeoutSeconds} seconds of the close and is left behind.")]
	internal static partial void ReaderNotStopped(ILogger logger, string host, int port, double timeoutSeconds);

	/// <summary>Logs that a channel was refused because the connection has no free channel.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="kind">The kind of channel that was asked for.</param>
	/// <param name="budget">The number of channels the connection allows.</param>
	[LoggerMessage(EventId = CHANNEL_REFUSED, EventName = "SshChannelRefused", Level = LogLevel.Debug, Message = "A {Kind} channel on {Host}:{Port} was refused: all {Budget} channels of the connection are in use.")]
	internal static partial void ChannelRefused(ILogger logger, string kind, string host, int port, int budget);

	/// <summary>Logs that a channel was closed because the device sent more data than the channel may buffer.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="kind">The kind of channel.</param>
	/// <param name="limit">The limit in bytes.</param>
	[LoggerMessage(EventId = CHANNEL_OVERFLOW, EventName = "SshChannelOverflow", Level = LogLevel.Warning, Message = "A {Kind} channel on {Host}:{Port} received more than {Limit} bytes while nobody was reading and was closed.")]
	internal static partial void ChannelOverflow(ILogger logger, string kind, string host, int port, int limit);
}
