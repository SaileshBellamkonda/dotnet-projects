// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>
/// The log messages of the transport, with the event ids from 18000 on.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshTransportLog
{
	[LocalizedLoggerMessage(18000, LogLevel.Debug, "The peer identified itself as {Software}.")]
	public static partial void PeerIdentified(ILogger? logger, string software);

	[LocalizedLoggerMessage(18001, LogLevel.Debug, "Keys were exchanged with {KeyExchange} and host key {HostKey}; the ciphers are {ClientCipher} from the client and {ServerCipher} from the server.")]
	public static partial void KeysExchanged(ILogger? logger, string keyExchange, string hostKey, string clientCipher, string serverCipher);

	[LocalizedLoggerMessage(18002, LogLevel.Warning, "No MAC is in effect: packets are not protected against tampering. This setting is for debugging only.")]
	public static partial void NoIntegrity(ILogger? logger);

	[LocalizedLoggerMessage(18003, LogLevel.Warning, "No cipher is in effect: packets are not encrypted. This setting is for debugging only.")]
	public static partial void NoConfidentiality(ILogger? logger);

	[LocalizedLoggerMessage(18004, LogLevel.Debug, "A new key exchange started.")]
	public static partial void RekeyStarted(ILogger? logger);

	[LocalizedLoggerMessage(18005, LogLevel.Debug, "The peer ended the connection with reason {Reason}: {Description}")]
	public static partial void PeerDisconnected(ILogger? logger, SshDisconnectReason reason, string description);

	[LocalizedLoggerMessage(18006, LogLevel.Information, "The connection ended with reason {Reason}.")]
	public static partial void Ended(ILogger? logger, SshDisconnectReason reason);

	[LocalizedLoggerMessage(18007, LogLevel.Debug, "The service {Service} was accepted.")]
	public static partial void ServiceAccepted(ILogger? logger, string service);

	[LocalizedLoggerMessage(18008, LogLevel.Warning, "The service {Service} was refused.")]
	public static partial void ServiceRefused(ILogger? logger, string service);

	[LocalizedLoggerMessage(18009, LogLevel.Warning, "A peer text filter failed, so the text of the peer is left out of the log. Error type: {ErrorType}.")]
	public static partial void PeerTextFilterFailed(ILogger? logger, string errorType);
}
