// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The SHA-2 hashes the key exchange methods use.</summary>
/// <remarks>Specification: RFC 5656 section 6.2.1; RFC 10042 section 2.3.</remarks>
public sealed class SshSha2Hash : ISshHash
{
	private SshSha2Hash()
	{
	}

	/// <summary>Gets SHA-256.</summary>
	/// <value>The hash of <c>nistp256</c> methods and of <c>rsa2048-sha256</c>.</value>
	public static SshSha2Hash Sha256 => throw new NotImplementedException();

	/// <summary>Gets SHA-384.</summary>
	/// <value>The hash of <c>nistp384</c> methods.</value>
	public static SshSha2Hash Sha384 => throw new NotImplementedException();

	/// <summary>Gets SHA-512.</summary>
	/// <value>The hash of <c>nistp521</c> methods.</value>
	public static SshSha2Hash Sha512 => throw new NotImplementedException();

	/// <inheritdoc />
	public int HashLength => throw new NotImplementedException();

	/// <inheritdoc />
	public void ComputeHash(ReadOnlySpan<byte> data, Span<byte> destination) => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshIncrementalHash CreateIncremental() => throw new NotImplementedException();
}
