// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>Remembers which chat message shows an approval, so that it can be updated when the approval ends.</summary>
/// <remarks>
/// <para>
/// An entry is named by the chat provider and the approval id, both compared character by character. It starts as a
/// reservation, which one caller wins before it posts, and gets the reference of the message once that is posted. A
/// caller that fails to post removes its reservation, so that a later delivery can try again.
/// </para>
/// <para>
/// An implementation may lose entries, for example at a restart or when it is full. A card without an entry is not
/// updated any more. The members are safe to call from several threads.
/// </para>
/// <para>
/// A durable implementation has to let a reservation without a message reference expire after a bounded time, longer
/// than a post can take. A process can die between reserving and posting, and a reservation that stays then keeps every
/// later delivery from posting the message.
/// </para>
/// </remarks>
public interface IWorkflowChatMessageStore
{
	/// <summary>Reserves the entry of an approval, so that only one caller posts its message.</summary>
	/// <param name="provider">The chat provider.</param>
	/// <param name="approvalId">The approval id.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> for the one caller that made the entry, and
	/// <see langword="false"/> while the entry exists.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="provider"/> or <paramref name="approvalId"/> is <see langword="null"/> or empty.</exception>
	Task<bool> TryReserveAsync(string provider, string approvalId, CancellationToken cancellationToken = default);

	/// <summary>Sets the message reference of a reserved entry.</summary>
	/// <param name="provider">The chat provider.</param>
	/// <param name="approvalId">The approval id.</param>
	/// <param name="reference">What the provider needs to find the message again, in a form the caller chooses. No secret.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the reference was stored, and
	/// <see langword="false"/> when there is no entry, for example because the approval ended while the message was posted.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when a string argument is <see langword="null"/> or empty.</exception>
	Task<bool> SetAsync(string provider, string approvalId, string reference, CancellationToken cancellationToken = default);

	/// <summary>Reads the message reference of an entry.</summary>
	/// <param name="provider">The chat provider.</param>
	/// <param name="approvalId">The approval id.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the reference, or <see langword="null"/> when there is no entry or its
	/// message is not posted yet.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="provider"/> or <paramref name="approvalId"/> is <see langword="null"/> or empty.</exception>
	Task<string?> ReadAsync(string provider, string approvalId, CancellationToken cancellationToken = default);

	/// <summary>Removes an entry. Removing one that does not exist does nothing.</summary>
	/// <param name="provider">The chat provider.</param>
	/// <param name="approvalId">The approval id.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="provider"/> or <paramref name="approvalId"/> is <see langword="null"/> or empty.</exception>
	Task RemoveAsync(string provider, string approvalId, CancellationToken cancellationToken = default);
}
