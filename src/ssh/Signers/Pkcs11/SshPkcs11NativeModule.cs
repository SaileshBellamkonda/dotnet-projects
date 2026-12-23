// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// One hold on a native module. Its sessions hold the module too, so it is finalized after the last of them.
/// </summary>
/// <remarks>
/// <para>
/// Specification: <see href="https://docs.oasis-open.org/pkcs11/pkcs11-base/v2.40/pkcs11-base-v2.40.html">OASIS PKCS#11
/// Base v2.40</see>, section 5.4.
/// </para>
/// </remarks>
internal sealed class SshPkcs11NativeModule(SshPkcs11Library library) : ISshPkcs11Module
{
	private int _disposed;

	public ISshPkcs11Session OpenSession(string? tokenLabel)
	{
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0 || !library.TryHold(), this);

		try
		{
			return new SshPkcs11NativeSession(library, library.OpenSession(tokenLabel));
		}
		catch
		{
			library.Release();

			throw;
		}
	}

	public void Dispose()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 0)
		{
			library.Release();
		}
	}
}
