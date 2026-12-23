// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// One use of a native module. Disposing it stops it opening sessions; the module stays initialized.
/// </summary>
/// <remarks>
/// <para>
/// Specification: <see href="https://docs.oasis-open.org/pkcs11/pkcs11-base/v2.40/pkcs11-base-v2.40.html">OASIS PKCS#11
/// Base v2.40</see>, section 5.4.
/// </para>
/// </remarks>
internal sealed class SshPkcs11NativeModule(SshPkcs11Library library) : ISshPkcs11Module
{
	private bool _disposed;

	public ISshPkcs11Session OpenSession(string? tokenLabel)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		return new SshPkcs11NativeSession(library, library.OpenSession(tokenLabel));
	}

	public void Dispose() => _disposed = true;
}
