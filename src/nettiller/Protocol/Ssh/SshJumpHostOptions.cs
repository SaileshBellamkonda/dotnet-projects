// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The jump host (bastion) a connection is tunnelled through.
/// </summary>
/// <remarks>
/// <para>
/// The client connects to the jump host, authenticates there, and reaches the device through a <c>direct-tcpip</c> channel of that connection (RFC 4254 section 7.2); nothing listens on this machine. The host key of the jump host is verified against its own entry in
/// <see cref="SshOptions.HostKeyFingerprints"/>; the host key of the device behind it is verified against the entry of the device (the logical target). Closing one connection closes the other. The settings are plain data so that they bind from configuration; secrets are never written to a log or an exception message.
/// </para>
/// </remarks>
public sealed class SshJumpHostOptions
{
	/// <summary>Gets or sets the host name or address of the jump host.</summary>
	/// <value>A host name or address; <see langword="null"/> or blank means no jump host.</value>
	public string? Host { get; set; }

	/// <summary>Gets or sets the SSH port of the jump host.</summary>
	/// <value>A port from 1 to 65535; <see cref="SshOptions.DEFAULT_PORT"/> by default.</value>
	public int Port { get; set; } = SshOptions.DEFAULT_PORT;

	/// <summary>Gets or sets the user name on the jump host.</summary>
	/// <value>A user name; required when <see cref="Host"/> is set.</value>
	public string? Username { get; set; }

	/// <summary>Gets or sets the password on the jump host.</summary>
	/// <value>The password, or <see langword="null"/>.</value>
	public string? Password { get; set; }

	/// <summary>Gets or sets an in-memory private key (PEM text, see <see cref="SshOptions"/> for the forms) for the jump host.</summary>
	/// <value>The key text, or <see langword="null"/>.</value>
	public string? PrivateKey { get; set; }

	/// <summary>Gets or sets the path of a private key file for the jump host.</summary>
	/// <value>A file path, or <see langword="null"/>.</value>
	public string? PrivateKeyPath { get; set; }

	/// <summary>Gets or sets the passphrase of an encrypted jump host key.</summary>
	/// <value>The passphrase, or <see langword="null"/>.</value>
	public string? PrivateKeyPassphrase { get; set; }
}
