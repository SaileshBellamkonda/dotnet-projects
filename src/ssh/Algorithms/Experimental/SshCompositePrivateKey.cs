// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>
/// An <c>ssh-mldsa87-p384</c> private key: an ML-DSA-87 key and an ECDSA key that sign together.
/// </summary>
/// <remarks>
/// <para>
/// Both keys are made for the composite and for nothing else, so there is no way to build one from a key that exists. A
/// stored key is read back by its key type.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-composite-sigs-01 sections 4.1.2, 4.2 and 7.
/// </para>
/// </remarks>
public sealed class SshCompositePrivateKey : ISshPrivateKey
{
	private SshCompositePrivateKey()
	{
	}

	/// <inheritdoc/>
	public SshPublicKey PublicKey => throw new NotImplementedException();

	/// <inheritdoc/>
	public IReadOnlyList<string> Algorithms => throw new NotImplementedException();

	/// <summary>Makes a new key.</summary>
	/// <returns>The key.</returns>
	/// <exception cref="PlatformNotSupportedException">Thrown when the platform has no ML-DSA.</exception>
	public static SshCompositePrivateKey Generate() => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public Memory<byte> ExportPkcs8PrivateKey() => throw new NotImplementedException();

	/// <inheritdoc/>
	public Memory<byte> ExportAgentPrivateKey() => throw new NotImplementedException();

	/// <inheritdoc/>
	public void Dispose() => throw new NotImplementedException();
}
