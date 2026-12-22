// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authentication;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// Accepts or refuses what a policy holds for approval.
/// </summary>
/// <remarks>
/// <para>
/// It is asked when a policy answers that approval is required. An answer counts for that one request only. No answer
/// within <see cref="SshServerOptions.ApprovalTimeout"/>, an exception or a missing approver denies. An instance is safe
/// to use from several threads at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshApprover
{
	/// <summary>Decides about one held request.</summary>
	/// <param name="request">What is held.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. It is cancelled when the time
	/// is up or the session ends, after which the answer has no effect.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the answer.</returns>
	ValueTask<SshApproval> ApproveAsync(SshApprovalRequest request, CancellationToken cancellationToken = default);
}
