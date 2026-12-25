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
/// The built-in one applies the lists of <see cref="SshServerDefenceOptions"/>, so a policy that restricts denies what
/// it does not want. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// With both lists empty the built-in one itself allows every address, so that a server without settings can be
/// reached: an address grants nothing, and a user still has to authenticate and be authorized. Test case TC-DEFENCE-006
/// fixes this, where a deny list alone leaves other addresses served; with an allow list every other address is refused.
/// </para>
/// <para>
/// An IPv4-mapped IPv6 address is judged as its IPv4 address. Behind a relay, the address is the one the header names,
/// which the carrier layer that reads it puts on the carrier.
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
