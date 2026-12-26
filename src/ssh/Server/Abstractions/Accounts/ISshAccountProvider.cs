// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>Finds the operating system account that a login name stands for.</summary>
/// <remarks>
/// <para>
/// The name comes from the peer and is untrusted. An implementation is safe to call from several threads at once.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public interface ISshAccountProvider
{
	/// <summary>Resolves a login name.</summary>
	/// <param name="userName">The name the client sent.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the account, or <see langword="null"/> when the name is not one an
	/// account can have or there is no account of it.
	/// </returns>
	/// <exception cref="IOException">Thrown when the system cannot be asked, which refuses the login.</exception>
	ValueTask<SshAccount?> FindAsync(string userName, CancellationToken cancellationToken = default);
}
