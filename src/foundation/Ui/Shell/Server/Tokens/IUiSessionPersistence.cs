// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Server.Tokens;

/// <summary>
/// Keeps the sign-ins where more than one node, or a restarted node, can read them.
/// </summary>
/// <remarks>
/// <para>
/// The store of a node keeps the live sign-ins of its own process and calls this seam to write what must survive, to load
/// a sign-in that it does not know, and to find the sign-ins of one session of the identity provider. A host that registers
/// none keeps every sign-in in the memory of the process.
/// </para>
/// <para>
/// An implementation honours <see cref="UiSessionSnapshot.ExpiresAt"/>: an entry whose time has passed is neither loaded
/// nor found, and a snapshot saved with a time in the past is not kept. Every method may be called from several threads
/// and several nodes at once. The snapshots hold secrets, so an implementation that leaves the process encrypts them.
/// </para>
/// </remarks>
public interface IUiSessionPersistence
{
	/// <summary>
	/// Keeps a sign-in, replacing the earlier snapshot of the same identifier.
	/// </summary>
	/// <param name="snapshot">The sign-in.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes once the snapshot is kept.</returns>
	Task SaveAsync(UiSessionSnapshot snapshot, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads a sign-in.
	/// </summary>
	/// <param name="id">The identifier that the sign-in cookie carries.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the snapshot, or <see langword="null"/> when there is none, it expired or it cannot be read.</returns>
	Task<UiSessionSnapshot?> LoadAsync(string id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Forgets a sign-in; an unknown identifier is no error.
	/// </summary>
	/// <param name="id">The identifier that the sign-in cookie carries.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes once the sign-in is forgotten.</returns>
	Task RemoveAsync(string id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Finds the sign-ins that came from one session of the identity provider, which a front-channel sign-out ends.
	/// </summary>
	/// <param name="issuer">The <c>iss</c> claim of the identity tokens.</param>
	/// <param name="providerSessionId">The <c>sid</c> claim of the identity tokens.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the identifiers of the sign-ins that are kept, none for an unknown session.</returns>
	Task<IReadOnlyList<string>> FindByProviderSessionAsync(string issuer, string providerSessionId, CancellationToken cancellationToken = default);
}
