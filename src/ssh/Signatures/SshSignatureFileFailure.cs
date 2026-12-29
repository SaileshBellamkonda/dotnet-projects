// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signatures;

/// <summary>
/// Why a signature file is not accepted.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-sshm-sshsig-format-00 sections 4 and 7.
/// </para>
/// </remarks>
public enum SshSignatureFileFailure
{
	/// <summary>No reason is known.</summary>
	None = 0,

	/// <summary>The text or the blob is not well formed, an empty namespace included.</summary>
	Malformed = 1,

	/// <summary>The blob has a higher version.</summary>
	UnsupportedVersion = 2,

	/// <summary>The signature is for another namespace.</summary>
	NamespaceMismatch = 3,

	/// <summary>The hash or signature algorithm is not accepted.</summary>
	AlgorithmNotAccepted = 4,

	/// <summary>The key that signed is not trusted.</summary>
	UntrustedKey = 5,

	/// <summary>The signature does not match the data.</summary>
	BadSignature = 6,
}
