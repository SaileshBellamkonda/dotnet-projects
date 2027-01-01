// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// The log messages of the server, with the event ids from 18200 on. Of what a peer sent, they carry its address and,
/// once it has authenticated, the user name it gave, escaped, cut and redacted as an identifier. A failure is named by
/// the type of its exception alone, whose message can hold anything.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshServerLog
{
	[LocalizedLoggerMessage(18200, LogLevel.Information, "The server listens on {EndPoint}.")]
	public static partial void Listening(ILogger? logger, string? endPoint);

	[LocalizedLoggerMessage(18201, LogLevel.Warning, "Accepting a connection failed; the listener goes on. Error type: {ErrorType}.")]
	public static partial void AcceptFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18202, LogLevel.Error, "The listener is closed, so no further connection is accepted. Error type: {ErrorType}.")]
	public static partial void ListenerLost(ILogger? logger, string errorType);

	// Peers can bring these about as often as they like, so they are not louder than this.
	[LocalizedLoggerMessage(18203, LogLevel.Debug, "A connection from {EndPoint} was refused: {Reason}.")]
	public static partial void Refused(ILogger? logger, string? endPoint, SshDisconnectReason reason);

	[LocalizedLoggerMessage(18204, LogLevel.Debug, "Connection {ConnectionId} ended: {Reason}.")]
	public static partial void Ended(ILogger? logger, string connectionId, SshDisconnectReason? reason);

	[LocalizedLoggerMessage(18205, LogLevel.Error, "Connection {ConnectionId} failed. Error type: {ErrorType}.")]
	public static partial void Failed(ILogger? logger, string errorType, string connectionId);

	[LocalizedLoggerMessage(18206, LogLevel.Warning, "A session program failed. Error type: {ErrorType}.")]
	public static partial void ProgramFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18207, LogLevel.Warning, "An authorization policy failed, so the request is refused. Error type: {ErrorType}.")]
	public static partial void PolicyFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18208, LogLevel.Warning, "Something of connection {ConnectionId} did not end in time and was left behind.")]
	public static partial void LeftBehind(ILogger? logger, string connectionId);

	[LocalizedLoggerMessage(18209, LogLevel.Warning, "Closing the listener failed. Error type: {ErrorType}.")]
	public static partial void CloseFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18210, LogLevel.Warning, "The system could not say whether an account is an administrator (error {Code}), so it is taken for one.")]
	public static partial void AccountLookupFailed(ILogger? logger, int code);

	[LocalizedLoggerMessage(18211, LogLevel.Warning, "A subsystem failed. Error type: {ErrorType}.")]
	public static partial void SubsystemFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18212, LogLevel.Warning, "The listener did not stop in time and was left behind.")]
	public static partial void ListenerLeftBehind(ILogger? logger);

	[LocalizedLoggerMessage(18213, LogLevel.Warning, "An address policy or the attempt guard did not answer for a connection, so it is refused. Error type: {ErrorType}.")]
	public static partial void AdmissionFailed(ILogger? logger, string errorType);

	// The name can single a person out, and now and then it is a password typed in the wrong field.
	[LocalizedLoggerMessage(18214, LogLevel.Debug, "Connection {ConnectionId}: {User} authenticated with {Methods}.")]
	public static partial void Authenticated(ILogger? logger, IRedactorProvider redactors, string connectionId, [IdentifierData] string user, string methods);

	[LocalizedLoggerMessage(18215, LogLevel.Debug, "Connection {ConnectionId}: the server listens for a {Protocol} forwarding.")]
	public static partial void ForwardingListening(ILogger? logger, string connectionId, string protocol);

	[LocalizedLoggerMessage(18216, LogLevel.Warning, "Connection {ConnectionId}: listening for a forwarding failed. Error type: {ErrorType}.")]
	public static partial void ListeningFailed(ILogger? logger, string connectionId, string errorType);

	[LocalizedLoggerMessage(18217, LogLevel.Debug, "Connection {ConnectionId}: a forwarded connection ended with a failure. Error type: {ErrorType}.")]
	public static partial void ForwardedConnectionEnded(ILogger? logger, string connectionId, string errorType);

	[LocalizedLoggerMessage(18218, LogLevel.Debug, "A connection from {EndPoint} was dropped while the carrier layer {Layer} was set up. Error type: {ErrorType}.")]
	public static partial void LayerFailed(ILogger? logger, string? endPoint, string? layer, string errorType);

	[LocalizedLoggerMessage(18219, LogLevel.Warning, "A plug-in of the server failed: {Plugin}. Error type: {ErrorType}.")]
	public static partial void PluginFailed(ILogger? logger, string plugin, string errorType);

	[LocalizedLoggerMessage(18220, LogLevel.Warning, "A connection hook failed and takes no part in this connection. Error: {ErrorType}.")]
	public static partial void HookFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18221, LogLevel.Warning, "The network process of connection {ConnectionId} ended without being told to. Exit code: {ExitCode}.")]
	public static partial void NetworkProcessEnded(ILogger? logger, string connectionId, int? exitCode);

	// The reason is made of what the process of an account says: printable characters, cut.
	[LocalizedLoggerMessage(18227, LogLevel.Warning, "Connection {ConnectionId}: the process of the account did not start a program: {Reason}")]
	public static partial void ProgramNotStarted(ILogger? logger, string connectionId, string reason);

	[LocalizedLoggerMessage(18228, LogLevel.Warning, "A process of an account for the role {Role} ended with exit code {ExitCode}.")]
	public static partial void HelperFailed(ILogger? logger, string role, string exitCode);

	[LocalizedLoggerMessage(18229, LogLevel.Warning, "The reload drops middleware, which new connections no longer run: {Middleware}")]
	public static partial void MiddlewareDropped(ILogger? logger, string middleware);

	[LocalizedLoggerMessage(18223, LogLevel.Warning, "A carrier that is not a socket was closed: a separated server serves it only with PumpInProcessCarriers.")]
	public static partial void CarrierNotServed(ILogger? logger);

	[LocalizedLoggerMessage(18226, LogLevel.Warning, "A login without proof was refused: SshAuthenticationRequirement.AllowsNone does not apply to a server with operating system accounts.")]
	public static partial void NoneRefusedForAccounts(ILogger logger);

	[LocalizedLoggerMessage(18224, LogLevel.Warning, "A connection to the front end feed was closed: its user is not the front end.")]
	public static partial void FeedPeerRefused(ILogger? logger);

	[LocalizedLoggerMessage(18225, LogLevel.Warning, "A connection to the front end feed was closed: the front end has {Limit} open already.")]
	public static partial void FeedLimitReached(ILogger? logger, int limit);

	[LocalizedLoggerMessage(18222, LogLevel.Warning, "No network process was started for connection {ConnectionId}: {Limit} are running.")]
	public static partial void NetworkProcessLimitReached(ILogger? logger, string connectionId, int limit);
}
