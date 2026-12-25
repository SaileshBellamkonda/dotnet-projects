// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// The status codes of the public key subsystem.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4819 section 3.3.1; RFC 7076 section 3.1.
/// </para>
/// </remarks>
public enum SshPublicKeyStatus
{
	/// <summary>The request was carried out.</summary>
	Success = 0,

	/// <summary>The user may not do this.</summary>
	AccessDenied = 1,

	/// <summary>No more keys can be stored.</summary>
	StorageExceeded = 2,

	/// <summary>The peer's version is too old.</summary>
	VersionNotSupported = 3,

	/// <summary>No such key.</summary>
	KeyNotFound = 4,

	/// <summary>The key's algorithm is not supported.</summary>
	KeyNotSupported = 5,

	/// <summary>The key is stored already and overwrite was not asked.</summary>
	KeyAlreadyPresent = 6,

	/// <summary>Anything else, a malformed request included.</summary>
	GeneralFailure = 7,

	/// <summary>The request is unknown.</summary>
	RequestNotSupported = 8,

	/// <summary>A critical attribute is not implemented.</summary>
	AttributeNotSupported = 9,

	/// <summary>No such certificate.</summary>
	CertificateNotFound = 192,

	/// <summary>The certificate format is not supported.</summary>
	CertificateNotSupported = 193,

	/// <summary>The certificate is stored already and overwrite was not asked.</summary>
	CertificateAlreadyPresent = 194,

	/// <summary>The action is against the access controls.</summary>
	ActionNotAuthorized = 195,

	/// <summary>The user may not create the namespace.</summary>
	CannotCreateNamespace = 196,
}
