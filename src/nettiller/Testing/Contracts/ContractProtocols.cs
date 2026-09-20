// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The descriptions of a session protocol that the contract scenarios use when a harness names none: one that stands in for SSH, one that stands in for Telnet and one of a protocol of its own.
/// </summary>
/// <remarks>
/// <para>
/// The package cannot reference the SSH or the Telnet package, so the two descriptors carry the values of the first-party protocols written out here: the key and the nominal default port (22 for SSH, 23 for Telnet),
/// the login style, the secrets that a session accepts. A harness that stands in for a protocol of its own passes its own descriptor to <see cref="DriverSetupSample.Protocol"/> or to <see cref="ContractCapabilityContext"/>.
/// </para>
/// </remarks>
public static class ContractProtocols
{
	/// <summary>Gets the description of a protocol that stands in for SSH.</summary>
	/// <value>A descriptor whose key is <c>ssh</c>, with the default port 22, that needs a user name and a password or a private key, and authenticates in the transport. It is shared and immutable.</value>
	public static TransportDescriptor SshLike { get; } = new()
	{
		Key = "ssh",
		DefaultPort = 22,
		RequiresUsername = true,
		AcceptedSecrets = TransportSecretKinds.Password | TransportSecretKinds.PrivateKey,
		Login = TransportLoginStyle.TransportAuthenticated,
		TelemetryName = "ssh",
	};

	/// <summary>Gets the description of a protocol that stands in for Telnet.</summary>
	/// <value>A descriptor whose key is <c>telnet</c>, with the default port 23, that needs a password, logs in with a dialog in the session, carries neither a file channel nor a connection without a shell, and skips the preflight of a configuration read. It is shared and immutable.</value>
	public static TransportDescriptor TelnetLike { get; } = new()
	{
		Key = "telnet",
		DefaultPort = 23,
		RequiresUsername = false,
		AcceptedSecrets = TransportSecretKinds.Password,
		Login = TransportLoginStyle.InBandDialog,
		SupportsFileChannel = false,
		SupportsShelllessConnection = false,
		TelemetryName = "telnet",
		SkipsConfigPreflight = true,
	};

	/// <summary>Creates the description of a protocol of its own.</summary>
	/// <param name="name">The name of the protocol: 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter.</param>
	/// <returns>A descriptor whose key is <paramref name="name"/>, that makes no statement about the user name or the secrets, authenticates in the transport and keeps every capability.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is not a valid protocol name.</exception>
	public static TransportDescriptor Custom(string name) => new()
	{
		Key = name,
		RequiresUsername = false,
		AcceptedSecrets = TransportSecretKinds.None,
		Login = TransportLoginStyle.TransportAuthenticated,
	};
}
