// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// Turns a host name that a peer asks a server to connect to or listen on into addresses.
/// </summary>
/// <remarks>
/// <para>
/// A server asks once for each request, judges one of the addresses, the first IPv4 one where there is one, and then
/// uses that address and no other, so that what the policies saw is what is connected to or listened on. An IP address
/// in text form is not passed here, and neither is <c>localhost</c> or the empty address of a listen request.
/// </para>
/// <para>
/// A name that gets no address, an exception and an answer that does not come in time all leave the name unresolved:
/// nothing is then connected to or listened on. An instance is safe to use from several threads at once. What the
/// system resolves is used where no resolver is selected.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshNameResolver
{
	/// <summary>Resolves one name.</summary>
	/// <param name="name">The name as the peer sent it. It is untrusted.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the addresses, empty when the name has none.</returns>
	ValueTask<IReadOnlyList<IPAddress>> ResolveAsync(string name, CancellationToken cancellationToken = default);
}
