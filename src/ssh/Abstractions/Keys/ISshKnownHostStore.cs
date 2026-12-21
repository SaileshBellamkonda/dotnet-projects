// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Keys;

/// <summary>
/// Keeps the host keys a client trusts and refuses.
/// </summary>
/// <remarks>
/// <para>
/// An implementation is safe to call from several threads at once. A store it cannot read completely fails the call
/// with <see cref="SshKeyException"/>: dropping a damaged entry could drop a revocation.
/// </para>
/// <para>
/// Specification: RFC 4251 section 4.1.
/// </para>
/// </remarks>
public interface ISshKnownHostStore
{
	/// <summary>Gets the entries that apply to a server.</summary>
	/// <param name="hostName">The name the caller connects to.</param>
	/// <param name="port">The port.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the entries, empty when there are none.</returns>
	ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default);

	/// <summary>Adds an entry.</summary>
	/// <param name="entry">The entry.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the entry is stored.</returns>
	ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default);
}
