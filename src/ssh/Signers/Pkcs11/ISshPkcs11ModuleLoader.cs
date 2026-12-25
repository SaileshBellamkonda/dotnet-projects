// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// Loads a PKCS#11 module. The signer passes the configured path only, never one a peer or a key file names.
/// </summary>
/// <remarks>
/// <para>
/// A module runs in this process with all its rights. An application replaces the loader to restrict what may be
/// loaded, or to put something else behind the signer.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshPkcs11ModuleLoader
{
	/// <summary>Loads and initializes a module.</summary>
	/// <param name="modulePath">The configured path.</param>
	/// <returns>The module, which the caller disposes.</returns>
	/// <exception cref="SshKeyException">
	/// Thrown with <see cref="SshKeyFailure.DeviceUnavailable"/> when there is no file, the file is not a library or it
	/// does not initialize as a module.
	/// </exception>
	ISshPkcs11Module Load(string modulePath);
}
