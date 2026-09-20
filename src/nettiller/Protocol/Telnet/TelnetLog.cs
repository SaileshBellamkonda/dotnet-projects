// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Log messages of the Telnet transport (event ids 1200 to 1299).
/// </summary>
/// <remarks>
/// <para>The templates are fixed and carry the endpoint and counts only: never what the device sent and never a credential.</para>
/// <para>
/// The event ids 1200 to 1299 are the block that this package reserves for itself (<see cref="Block"/>), inside the connection thousand of the NetTiller log catalogue. The tests of the package ask <see cref="LogEventBlocks.Check(string, LogEventRange)"/> whether
/// the block is free and check every id of the log messages against it.
/// </para>
/// </remarks>
internal static partial class TelnetLog
{
	/// <summary>The owner of the block: the full name of this assembly, as the owner of every verb of the package is.</summary>
	internal const string OWNER = NetTillerTelnetBuilderExtensions.OWNER;

	/// <summary>The first id of the block that this package reserves.</summary>
	internal const int FIRST = 1200;

	/// <summary>The last id of the block that this package reserves.</summary>
	internal const int LAST = 1299;

	/// <summary>The id of the message that tells a connection is being made over Telnet.</summary>
	internal const int CONNECTION_USED = 1200;

	/// <summary>The id of the message that tells opening a connection failed.</summary>
	internal const int CONNECT_FAILED = 1201;

	/// <summary>The id of the message that tells the device closed the connection or it failed.</summary>
	internal const int CONNECTION_CLOSED = 1202;

	/// <summary>The id of the message that tells the device sent more output than the session can buffer.</summary>
	internal const int OUTPUT_LIMIT_EXCEEDED = 1203;

	/// <summary>The id of the message that tells the device broke a bound of the protocol parser.</summary>
	internal const int PROTOCOL_VIOLATION = 1204;

	/// <summary>The id of the message that tells the receive loop of a closed connection did not stop in time.</summary>
	internal const int RECEIVE_LOOP_NOT_STOPPED = 1205;

	/// <summary>The id of the message that tells the writes resumed because the device sent XOFF and no XON within the hold limit.</summary>
	internal const int FLOW_CONTROL_TIMED_OUT = 1206;

	/// <summary>Gets the block of the package: the area that names it and the ids that it owns.</summary>
	/// <value>The block that the package reserves with <see cref="LogEventBlocks.Check(string, LogEventRange)"/>.</value>
	internal static LogEventRange Block { get; } = new("Connection (Telnet transport)", FIRST, LAST);

	/// <summary>Logs that a connection is being made over Telnet: cleartext, unpinned, and without a jump host.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <remarks>Logged once per connection attempt, so an operator sees every device a credential domain reaches in cleartext.</remarks>
	[LoggerMessage(EventId = CONNECTION_USED, EventName = "TelnetConnectionUsed", Level = LogLevel.Warning, Message = "Connecting to {Host}:{Port} over Telnet (cleartext, no host-key pinning, no jump host).")]
	internal static partial void ConnectionUsed(ILogger logger, string host, int port);

	/// <summary>Logs that opening a connection failed (the failure is thrown to the caller, which owns reporting it).</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="outcome">The kind of failure: a type or an enumeration name.</param>
	[LoggerMessage(EventId = CONNECT_FAILED, EventName = "TelnetConnectFailed", Level = LogLevel.Debug, Message = "Connecting to {Host}:{Port} over Telnet failed. Outcome={Outcome}.")]
	internal static partial void ConnectFailed(ILogger logger, string host, int port, string outcome);

	/// <summary>Logs that the device closed the connection or it failed.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="graceful"><see langword="true"/> for an orderly close by the device, <see langword="false"/> for a reset or another failure.</param>
	[LoggerMessage(EventId = CONNECTION_CLOSED, EventName = "TelnetConnectionClosed", Level = LogLevel.Debug, Message = "The Telnet connection to {Host}:{Port} was closed by the device. Graceful={Graceful}.")]
	internal static partial void ConnectionClosed(ILogger logger, string host, int port, bool graceful);

	/// <summary>Logs that the device sent more output than the session can buffer.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="limit">The limit in characters.</param>
	[LoggerMessage(EventId = OUTPUT_LIMIT_EXCEEDED, EventName = "TelnetOutputLimitExceeded", Level = LogLevel.Warning, Message = "The device {Host}:{Port} sent more than {Limit} characters while nobody was reading; the connection is being closed.")]
	internal static partial void OutputLimitExceeded(ILogger logger, string host, int port, int limit);

	/// <summary>Logs that the device broke a bound of the protocol parser and the connection is being closed.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="violation">The bound that was broken.</param>
	[LoggerMessage(EventId = PROTOCOL_VIOLATION, EventName = "TelnetProtocolViolation", Level = LogLevel.Warning, Message = "The device {Host}:{Port} broke a bound of the Telnet parser ({Violation}); the connection is being closed.")]
	internal static partial void ProtocolViolation(ILogger logger, string host, int port, TelnetViolation violation);

	/// <summary>Logs that the receive loop of a closed connection did not stop in time and is left behind.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="timeoutSeconds">The close limit in seconds.</param>
	[LoggerMessage(EventId = RECEIVE_LOOP_NOT_STOPPED, EventName = "TelnetReceiveLoopNotStopped", Level = LogLevel.Warning, Message = "The receive loop of the Telnet connection to {Host}:{Port} did not stop within {TimeoutSeconds} seconds of the close and is left behind.")]
	internal static partial void ReceiveLoopNotStopped(ILogger logger, string host, int port, double timeoutSeconds);

	/// <summary>Logs that the writes resumed because the device sent XOFF and no XON within the hold limit.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="timeoutSeconds">The hold limit in seconds.</param>
	[LoggerMessage(EventId = FLOW_CONTROL_TIMED_OUT, EventName = "TelnetFlowControlTimedOut", Level = LogLevel.Debug, Message = "The Telnet device {Host}:{Port} sent XOFF and no XON within {TimeoutSeconds} seconds; writes resume.")]
	internal static partial void FlowControlTimedOut(ILogger logger, string host, int port, double timeoutSeconds);
}
