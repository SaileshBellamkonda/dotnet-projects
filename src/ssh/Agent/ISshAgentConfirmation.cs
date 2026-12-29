// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Asks the user whether a key may be used.
/// </summary>
/// <remarks>
/// <para>
/// An agent asks once for every signature with a key that was added with the confirm constraint, and computes nothing
/// before the answer. An implementation is safe to call for several requests at once.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 5.2.7.2 and 5.6.
/// </para>
/// </remarks>
public interface ISshAgentConfirmation
{
	/// <summary>Asks about one use of a key.</summary>
	/// <param name="request">What to ask.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> to sign. An exception refuses.
	/// </returns>
	ValueTask<bool> ConfirmAsync(SshAgentConfirmationRequest request, CancellationToken cancellationToken = default);
}
