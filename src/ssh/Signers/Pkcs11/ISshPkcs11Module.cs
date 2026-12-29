// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// A loaded PKCS#11 module. Disposing it releases what the loader holds for this use of the module.
/// </summary>
/// <remarks>
/// <para>
/// The module of <see cref="SshPkcs11NativeModuleLoader"/> stays loaded and initialized when disposed.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshPkcs11Module : IDisposable
{
	/// <summary>Opens a session on a token.</summary>
	/// <param name="tokenLabel">The token's label, or <see langword="null"/> when the module has exactly one token.</param>
	/// <returns>The session, which the caller disposes.</returns>
	/// <exception cref="SshKeyException">
	/// Thrown with <see cref="SshKeyFailure.DeviceUnavailable"/> when no such token is present.
	/// </exception>
	ISshPkcs11Session OpenSession(string? tokenLabel);
}
