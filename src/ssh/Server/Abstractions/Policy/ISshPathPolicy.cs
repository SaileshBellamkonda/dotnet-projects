// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// Decides what a user may do with a path of a file service.
/// </summary>
/// <remarks>
/// <para>
/// Policies combine as <see cref="ISshAuthorizationPolicy"/> does, and what no policy allows is denied. The path asked
/// about is the one that is then used, with <c>..</c> and links resolved. For an operation on a link itself, such as
/// removing, renaming or reading it, it is the path of the link, and nothing is asked about what the link points to. An
/// instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshPathPolicy
{
	/// <summary>Decides about one use of a path.</summary>
	/// <param name="request">The user, the path and the use.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the decision. An exception denies.
	/// </returns>
	ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default);
}
