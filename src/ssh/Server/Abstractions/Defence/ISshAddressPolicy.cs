// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Defence;

/// <summary>
/// Decides which client addresses are served, before any key exchange work.
/// </summary>
/// <remarks>
/// <para>
/// Policies combine as <see cref="ISshAuthorizationPolicy"/> does: a denial wins, and at least one policy has to allow.
/// The built-in one applies the lists of <see cref="SshServerDefenceOptions"/> and allows every address when they are
/// empty, so a policy that restricts denies what it does not want. An instance is safe to use from several threads at
/// once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshAddressPolicy
{
	/// <summary>Decides about an address.</summary>
	/// <param name="remoteEndPoint">The address of the client, or <see langword="null"/> when the carrier has none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the decision. An exception refuses the connection.</returns>
	ValueTask<SshAuthorizationDecision> AuthorizeAsync(EndPoint? remoteEndPoint, CancellationToken cancellationToken = default);
}
