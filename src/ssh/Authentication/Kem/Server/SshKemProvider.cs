// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Authentication.Kem.Server;

// Encapsulation by the class library.
// Specification: draft-liu-sshm-kem-userauth-00 sections 4.1 and 5; FIPS 203.
internal sealed class SshKemProvider : ISshKemProvider
{
	public bool IsSupported => MLKem.IsSupported;

	public ValueTask EncapsulateAsync(
		string algorithm,
		ReadOnlyMemory<byte> encapsulationKey,
		Memory<byte> ciphertext,
		Memory<byte> sharedSecret,
		CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		SshKemParameterSet set = SshKemParameterSet.Find(algorithm)
			?? throw new ArgumentException("The algorithm is not one of the method.", nameof(algorithm));
		using MLKem key = MLKem.ImportEncapsulationKey(set.Set, encapsulationKey.Span);
		key.Encapsulate(ciphertext.Span, sharedSecret.Span);

		return ValueTask.CompletedTask;
	}
}
