// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Gives an agent the keys of a token, such as a smart card, through a library the operator trusts.
/// </summary>
/// <remarks>
/// <para>
/// An agent asks only the provider whose library a client names, and refuses every other name without loading anything.
/// Removing the token or stopping the agent disposes the signers that are disposable.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 5.2.6, 5.4 and 10.
/// </para>
/// </remarks>
public interface ISshAgentTokenProvider
{
	/// <summary>Gets the name a client gives to choose this provider.</summary>
	/// <value>Usually the path of the provider library. It does not change.</value>
	string Library { get; }

	/// <summary>Loads the keys of the token.</summary>
	/// <param name="pin">The PIN the client sent. It is valid until the task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns a signer for each key.</returns>
	/// <exception cref="SshKeyException">
	/// Thrown when the token cannot be used, with <see cref="SshKeyFailure.WrongPin"/> for a wrong PIN.
	/// </exception>
	ValueTask<IReadOnlyList<ISshSigner>> LoadAsync(ReadOnlyMemory<char> pin, CancellationToken cancellationToken = default);
}
