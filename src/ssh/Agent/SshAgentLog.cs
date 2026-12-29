// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The log records of the agent and of agent forwarding. No record holds a private key, a passphrase or what was
/// signed.
/// </summary>
/// <remarks>
/// <para>
/// The comment of a key often names a user and a host, so it is classified and redacted before a provider sees it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static partial class SshAgentLog
{
	[LocalizedLoggerMessage(17700, LogLevel.Debug, "The agent added the key {Fingerprint} ({Comment}).")]
	public static partial void KeyAdded(ILogger? logger, IRedactorProvider redactors, string fingerprint, [IdentifierData] string comment);

	[LocalizedLoggerMessage(17701, LogLevel.Debug, "The user was asked about a signature with the key {Fingerprint} ({Comment}); allowed: {Allowed}.")]
	public static partial void Confirmed(ILogger? logger, IRedactorProvider redactors, string fingerprint, [IdentifierData] string comment, bool allowed);

	[LocalizedLoggerMessage(17702, LogLevel.Warning, "The agent closed a connection that announced a message of {Length} bytes.")]
	public static partial void MessageRefused(ILogger? logger, uint length);

	[LocalizedLoggerMessage(17703, LogLevel.Warning, "The agent closed a new connection: it serves {Maximum} at once.")]
	public static partial void ConnectionRefused(ILogger? logger, int maximum);

	[LocalizedLoggerMessage(17704, LogLevel.Debug, "A request of type {RequestType} failed with {ErrorType}.")]
	public static partial void RequestFailed(ILogger? logger, byte requestType, string errorType);

	[LocalizedLoggerMessage(17705, LogLevel.Warning, "A key of the agent failed to be disposed with {ErrorType}.")]
	public static partial void DisposalFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(17706, LogLevel.Warning, "No endpoint could be made for a forwarded agent: {ErrorType}.")]
	public static partial void EndpointFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(17707, LogLevel.Debug, "A forwarded agent channel ended with {ErrorType}.")]
	public static partial void ChannelFailed(ILogger? logger, string errorType);
}
