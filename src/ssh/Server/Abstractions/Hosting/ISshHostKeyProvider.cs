// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// Gives the host keys of a server.
/// </summary>
/// <remarks>
/// <para>
/// A server offers the keys of all its providers. For each signature algorithm it uses the first key that has it, in the
/// order the providers were added. It does not start without a key. Keys are asked for at start and again for each new
/// connection, so they can be changed without a restart. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 6.6 and 8.
/// </para>
/// </remarks>
public interface ISshHostKeyProvider
{
	/// <summary>Gets the host keys.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the signers, which the provider owns. They stay usable while the
	/// connections that got them last.
	/// </returns>
	ValueTask<IReadOnlyList<ISshSigner>> GetHostKeysAsync(CancellationToken cancellationToken = default);
}
