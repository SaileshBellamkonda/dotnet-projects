// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Keys;

/// <summary>
/// What went wrong with a key, a key file, a key store or a signer.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshKeyFailure
{
	/// <summary>No more specific value applies.</summary>
	Unspecified,

	/// <summary>The data is damaged or does not have the expected form.</summary>
	Malformed,

	/// <summary>The key type, file kind or format version is not supported.</summary>
	Unsupported,

	/// <summary>A passphrase is needed, or the one given is wrong.</summary>
	Passphrase,

	/// <summary>A configured limit, such as a file size or an iteration count, is exceeded.</summary>
	LimitExceeded,

	/// <summary>The key cannot sign with the requested algorithm.</summary>
	AlgorithmNotSupported,

	/// <summary>No key is found under the given name, label or thumbprint.</summary>
	KeyNotFound,

	/// <summary>The PIN of a device is wrong. It is not tried again unasked.</summary>
	WrongPin,

	/// <summary>A module, device or agent cannot be loaded or reached.</summary>
	DeviceUnavailable,

	/// <summary>A token was removed while it was in use.</summary>
	DeviceRemoved,

	/// <summary>A key file can be read or changed by more users than it may be.</summary>
	UnsafePermissions,
}
