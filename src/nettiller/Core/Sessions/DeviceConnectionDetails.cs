// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Describes what the transport learned about the device while connecting.
/// </summary>
/// <remarks>
/// Every member is public information (server identification and the host key fingerprint), never a secret.
/// </remarks>
public sealed record DeviceConnectionDetails
{
	/// <summary>Gets the SSH server identification string.</summary>
	/// <value>A version string such as <c>SSH-2.0-OpenSSH_9.6</c>, or <see langword="null"/>.</value>
	public string? ServerVersion { get; init; }

	/// <summary>Gets the algorithm name of the host key the server presented.</summary>
	/// <value>An algorithm name such as <c>ssh-ed25519</c>, or <see langword="null"/>.</value>
	public string? HostKeyName { get; init; }

	/// <summary>Gets the SHA-256 fingerprint of the host key the server presented.</summary>
	/// <value>An unpadded base64 fingerprint, or <see langword="null"/>.</value>
	public string? HostKeyFingerprintSha256 { get; init; }
}
