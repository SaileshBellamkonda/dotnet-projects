// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Authentication;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// The questions and answers of one keyboard-interactive request.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4256 sections 3.1 to 3.4.
/// </para>
/// </remarks>
public interface ISshInteractiveConversation
{
	/// <summary>Gets the user.</summary>
	/// <value>Untrusted until the request passed.</value>
	string UserName { get; }

	/// <summary>Gets the address of the client.</summary>
	/// <value><see langword="null"/> when the carrier has none.</value>
	EndPoint? RemoteEndPoint { get; }

	/// <summary>Gets what the client said it prefers.</summary>
	/// <value>Untrusted; often empty.</value>
	string Submethods { get; }

	/// <summary>Sends a round of questions and waits for the answers.</summary>
	/// <param name="round">The questions; none of them is empty.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns one answer for each question, in order. The libraries overwrite
	/// the arrays with zeros when the conversation ends.
	/// </returns>
	/// <exception cref="SshException">Thrown when the number of answers does not fit.</exception>
	ValueTask<IReadOnlyList<char[]>> AskAsync(SshPromptRound round, CancellationToken cancellationToken = default);
}
