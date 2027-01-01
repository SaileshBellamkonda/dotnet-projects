// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Features;

/// <summary>
/// The seams of the SSH libraries: the places a verb records on.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshFeatureSeams
{
	/// <summary>The contract version a package states.</summary>
	public const string CONTRACT = "contract";

	/// <summary>Key exchange methods, ordered.</summary>
	public const string KEY_EXCHANGE = "key-exchange";

	/// <summary>Public key algorithms, ordered.</summary>
	public const string PUBLIC_KEY_ALGORITHM = "public-key-algorithm";

	/// <summary>Ciphers, ordered.</summary>
	public const string CIPHER = "cipher";

	/// <summary>MAC algorithms, ordered.</summary>
	public const string MAC = "mac";

	/// <summary>Compression methods, ordered.</summary>
	public const string COMPRESSION = "compression";

	/// <summary>Key types, keyed.</summary>
	public const string KEY_TYPE = "key-type";

	/// <summary>The limits of a connection, one item that can be changed.</summary>
	public const string LIMITS = "limits";

	/// <summary>The connector that opens carriers, exclusive and of the whole container.</summary>
	public const string CARRIER_CONNECTOR = "carrier-connector";

	/// <summary>Layers over accepted carriers, ordered.</summary>
	public const string CARRIER_LAYER = "carrier-layer";

	/// <summary>The host key verifier, exclusive.</summary>
	public const string HOST_KEY_VERIFIER = "host-key-verifier";

	/// <summary>The signer of the client's key, exclusive.</summary>
	public const string SIGNER = "signer";

	/// <summary>The store of trusted host keys, exclusive.</summary>
	public const string KNOWN_HOST_STORE = "known-host-store";

	/// <summary>The store of authorized keys, exclusive.</summary>
	public const string AUTHORIZED_KEY_STORE = "authorized-key-store";

	/// <summary>What gives passphrases and PINs, exclusive.</summary>
	public const string SECRET_PROVIDER = "secret-provider";

	/// <summary>Protocol extensions, keyed by name.</summary>
	public const string EXTENSION = "extension";

	/// <summary>Authentication methods of the client, keyed; the server's have a seam of their own.</summary>
	public const string AUTHENTICATION_METHOD = "authentication-method";

	/// <summary>Audit sinks, any number.</summary>
	public const string AUDIT_SINK = "audit-sink";

	/// <summary>The audit trail between the libraries and the sinks.</summary>
	public const string AUDIT_TRAIL = "audit-trail";

	/// <summary>Filters of the text of a peer that is logged, keyed. Several all apply, in order.</summary>
	public const string PEER_TEXT_FILTER = "peer-text-filter";

	/// <summary>The session recorder, exclusive.</summary>
	public const string SESSION_RECORDER = "session-recorder";

	/// <summary>Subsystems, keyed.</summary>
	public const string SUBSYSTEM = "subsystem";

	/// <summary>Forwarding protocols, keyed.</summary>
	public const string FORWARDING_PROTOCOL = "forwarding-protocol";

	/// <summary>Connectors of forwarding protocols, keyed by protocol name.</summary>
	public const string FORWARDING_CONNECTOR = "forwarding-connector";

	/// <summary>Listener factories of forwarding protocols, keyed by protocol name.</summary>
	public const string FORWARDING_LISTENER = "forwarding-listener";

	/// <summary>Forwarding policies, any number.</summary>
	public const string FORWARDING_POLICY = "forwarding-policy";

	/// <summary>What resolves the host names of forwarding requests on a server, exclusive.</summary>
	public const string FORWARDING_NAME_RESOLVER = "forwarding-name-resolver";

	/// <summary>Channel handlers, keyed by channel type.</summary>
	public const string CHANNEL_HANDLER = "channel-handler";

	/// <summary>Global request handlers, keyed by request name.</summary>
	public const string GLOBAL_REQUEST_HANDLER = "global-request-handler";

	/// <summary>Channel request handlers, keyed by channel type and request name with <c>/</c> between.</summary>
	public const string CHANNEL_REQUEST_HANDLER = "channel-request-handler";

	/// <summary>Restrictions of security profiles, keyed by profile name. Several all apply.</summary>
	public const string RESTRICTION = "restriction";

	/// <summary>Hooks that take part in the connections of a client or a server, keyed by feature. Several all apply.</summary>
	public const string CONNECTION_HOOK = "connection-hook";

	/// <summary>Middleware of a server, ordered.</summary>
	public const string SERVER_MIDDLEWARE = "server-middleware";

	/// <summary>Middleware of a client, ordered.</summary>
	public const string CLIENT_MIDDLEWARE = "client-middleware";
}
