// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Keeps the single use tokens of acknowledge links.
/// </summary>
/// <remarks>
/// <para>
/// The store sees only the SHA-256 hash of a token, never the token: the caller hashes it, and a member that takes a hash
/// throws <see cref="ArgumentException"/> unless it is <see cref="TokenHashLength"/> bytes long. Expiry is judged by the
/// clock of the store.
/// </para>
/// <para>
/// Every member is safe to call from several processes at once. A failure of the store is an exception, never a
/// <see langword="null"/> answer.
/// </para>
/// </remarks>
public interface IOpsRotaPlusAcknowledgeTokenStore
{
	/// <summary>The length in bytes of a token hash.</summary>
	const int TokenHashLength = 32;

	/// <summary>
	/// Keeps a new token.
	/// </summary>
	/// <param name="request">The hash, the alert, the user and the expiry of the token.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentException">Thrown when the hash has the wrong length or the user identifier is empty.</exception>
	Task CreateAsync(AcknowledgeTokenCreateRequest request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Gets what is known about a token, without using it.
	/// </summary>
	/// <param name="tokenHash">The hash of the token.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the token, or <see langword="null"/> when no token has the hash.</returns>
	/// <exception cref="ArgumentException">Thrown when the hash has the wrong length.</exception>
	/// <remarks>This member changes nothing.</remarks>
	Task<AcknowledgeToken?> FindAsync(ReadOnlyMemory<byte> tokenHash, CancellationToken cancellationToken = default);

	/// <summary>
	/// Uses a token, so that it cannot be used again.
	/// </summary>
	/// <param name="tokenHash">The hash of the token.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the alert and user of the token, or <see langword="null"/> when nothing was used.</returns>
	/// <exception cref="ArgumentException">Thrown when the hash has the wrong length.</exception>
	/// <remarks>
	/// Only an unused, unexpired token of an alert that is not <see cref="AlertStatus.Resolved"/> is used, in one atomic
	/// step, so of concurrent calls only one gets an answer. Otherwise nothing changes. The alert itself is not changed:
	/// the caller acknowledges it first and uses the token afterwards, so that a failed acknowledge leaves the token
	/// usable and a used one cannot acknowledge the alert again when it is reopened or reassigned.
	/// </remarks>
	Task<AcknowledgeTokenUse?> ConsumeAsync(ReadOnlyMemory<byte> tokenHash, CancellationToken cancellationToken = default);
}
