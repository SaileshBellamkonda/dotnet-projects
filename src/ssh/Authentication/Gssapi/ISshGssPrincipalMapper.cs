// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The local policy that says which user a principal may log in as. A server has no default: without a mapper that
/// accepts it, a principal is refused.
/// </summary>
/// <remarks>
/// <para>
/// It serves all connections at once.
/// </para>
/// <para>
/// Specification: RFC 4462 sections 3.1 and 3.2.
/// </para>
/// </remarks>
public interface ISshGssPrincipalMapper
{
	/// <summary>Maps a principal to the user it logs in as.</summary>
	/// <param name="principal">The authenticated principal.</param>
	/// <param name="requestedUserName">The user the client asks for; empty when it leaves the choice to the server.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <paramref name="requestedUserName"/> when the principal may log in
	/// as that user, or the user of the principal when the name is empty; <see langword="null"/> refuses. Any other name
	/// than a non-empty requested one refuses as well.
	/// </returns>
	ValueTask<string?> MapAsync(string principal, string requestedUserName, CancellationToken cancellationToken = default);
}
