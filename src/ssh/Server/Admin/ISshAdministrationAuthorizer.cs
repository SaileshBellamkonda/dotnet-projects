// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// Decides which administrator may carry out which action.
/// </summary>
/// <remarks>
/// <para>
/// Every action is asked about. Without an authorizer every action is refused, and so is one whose decision throws.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshAdministrationAuthorizer
{
	/// <summary>Decides one action.</summary>
	/// <param name="request">Who asks for what.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns whether the action is allowed.</returns>
	ValueTask<bool> AuthorizeAsync(SshAdministrationRequest request, CancellationToken cancellationToken = default);
}
