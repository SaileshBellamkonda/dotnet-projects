// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// A public key in its SSH wire encoding.
/// </summary>
/// <remarks>
/// <para>
/// The type carries bytes only, so a key type that .NET has no class for works the same as one it has. Creating an
/// instance neither parses nor validates the blob.
/// </para>
/// <para>
/// The instance does not copy <see cref="Blob"/>. Whoever creates it passes memory that is never written or reused
/// afterwards, so a holder may keep the instance for as long as it likes and share it between threads. Two keys are
/// the same key when the bytes of their blobs are equal; instances themselves compare by reference.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.6.
/// </para>
/// </remarks>
public sealed class SshPublicKey
{
	/// <summary>Gets the key type name the blob starts with.</summary>
	/// <value>For example <c>ssh-rsa</c>. This is not always the name of the signature algorithm in use.</value>
	public required string KeyType { get; init; }

	/// <summary>Gets the encoded public key.</summary>
	/// <value>The complete blob, its leading key type string included.</value>
	public required ReadOnlyMemory<byte> Blob { get; init; }
}
