// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Ssh;
using GoldBull.NetTiller.Protocol.Telnet;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// Creates the <see cref="TransportDescriptor"/> that a test double of a session protocol is registered with, so that a double which stands in for SSH or Telnet is described like the real protocol and a double of a protocol of its own
/// is described like a plain custom one.
/// </summary>
/// <remarks>
/// <para>
/// The members are static extension members of <see cref="TransportDescriptor"/>, so a test writes <c>TransportDescriptor.ForSshLike()</c> where the registration of a double needs a descriptor. The two descriptors of the first-party protocols
/// equal the ones that <c>UseSshProtocol</c> and <c>UseTelnetProtocol</c> register (the protocol test projects assert that), and they declare the default port of the protocol (<see cref="SshOptions.DEFAULT_PORT"/> for SSH and <see cref="TelnetOptions.DEFAULT_PORT"/> for Telnet).
/// </para>
/// </remarks>
public static class TransportDescriptorFactories
{
	// CA1034 fires on the compiler-generated wrapper type behind every extension(...) block; RCS1263 does not recognize a <param> tag on the extension's own receiver parameter. Both are false positives specific to
	// this C# 14 syntax, not yet understood by these analyzer versions.
#pragma warning disable CA1034, RCS1263
	/// <summary>
	/// Defines the static factory members of <see cref="TransportDescriptor"/> for test doubles.
	/// </summary>
	extension(TransportDescriptor)
	{
		/// <summary>Creates the descriptor of a double that stands in for the SSH protocol.</summary>
		/// <returns>A descriptor whose key is <see cref="TestProtocols.SSH"/>, with the default port 22, that needs a user name and a password or a private key, authenticates in the transport and carries a file channel and a connection without a shell.</returns>
		public static TransportDescriptor ForSshLike() => new()
		{
			Key = TestProtocols.SSH,
			DefaultPort = SshOptions.DEFAULT_PORT,
			RequiresUsername = true,
			AcceptedSecrets = TransportSecretKinds.Password | TransportSecretKinds.PrivateKey,
			Login = TransportLoginStyle.TransportAuthenticated,
			TelemetryName = TestProtocols.SSH,
		};

		/// <summary>Creates the descriptor of a double that stands in for the Telnet protocol.</summary>
		/// <returns>A descriptor whose key is <see cref="TestProtocols.TELNET"/>, with the default port 23, that needs a password, logs in with a dialog in the session, carries neither a file channel nor a connection without a shell, and skips the preflight of a configuration read.</returns>
		public static TransportDescriptor ForTelnetLike() => new()
		{
			Key = TestProtocols.TELNET,
			DefaultPort = TelnetOptions.DEFAULT_PORT,
			RequiresUsername = false,
			AcceptedSecrets = TransportSecretKinds.Password,
			Login = TransportLoginStyle.InBandDialog,
			SupportsFileChannel = false,
			SupportsShelllessConnection = false,
			TelemetryName = TestProtocols.TELNET,
			SkipsConfigPreflight = true,
		};

		/// <summary>Creates the descriptor of a double of a protocol of its own.</summary>
		/// <param name="name">The name of the protocol: 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter.</param>
		/// <returns>A descriptor whose key is <paramref name="name"/>, that makes no statement about the user name or the secrets, authenticates in the transport, keeps every capability and is reported to the telemetry as <c>other</c>.</returns>
		/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentException"><paramref name="name"/> is not a valid protocol name.</exception>
		public static TransportDescriptor ForCustom(string name) => new()
		{
			Key = name,
			RequiresUsername = false,
			AcceptedSecrets = TransportSecretKinds.None,
			Login = TransportLoginStyle.TransportAuthenticated,
		};
	}
#pragma warning restore CA1034, RCS1263
}
