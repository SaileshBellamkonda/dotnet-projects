// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// Answers the questions of the <c>keyboard-interactive</c> method.
/// </summary>
/// <remarks>
/// <para>
/// An instance is safe to use from several threads at once. Answers are never logged.
/// </para>
/// <para>
/// Specification: RFC 4256 sections 3.3 and 3.4.
/// </para>
/// </remarks>
public interface ISshPromptHandler
{
	/// <summary>Answers one round of questions.</summary>
	/// <param name="request">The server, the user and the round, whose text is untrusted.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns one answer for each question, in order, or
	/// <see langword="null"/> to give up the method. The arrays pass to the caller, which overwrites them with zeros.
	/// </returns>
	ValueTask<IReadOnlyList<char[]>?> AnswerAsync(SshPromptRequest request, CancellationToken cancellationToken = default);
}
