// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

/// <summary>Signs checkpoints with a key that the host holds. The key is never stored in the database.</summary>
public interface ILogCheckpointSigner
{
	/// <summary>Gets the id of the key.</summary>
	/// <value>The SHA-256 of the public key in its subject public key info form, lower case hexadecimal.</value>
	string KeyId { get; }

	/// <summary>Signs data.</summary>
	/// <param name="data">The data.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A task that returns the ECDSA P-384 signature of the SHA-384 of the data, as the two numbers of 48 bytes each
	/// (IEEE P1363).
	/// </returns>
	ValueTask<byte[]> SignAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);
}
