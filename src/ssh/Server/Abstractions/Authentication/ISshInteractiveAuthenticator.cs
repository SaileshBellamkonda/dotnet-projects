// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// Authenticates a user by asking questions, for the <c>keyboard-interactive</c> method.
/// </summary>
/// <remarks>
/// <para>
/// An unknown user is asked the usual questions too. How long the questions and the answer take can tell a client whether
/// a user exists, and the server only holds back a failure by its set delay: an implementation takes as long for an
/// unknown user as for a known one. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4256 sections 3.1 to 3.4.
/// </para>
/// </remarks>
public interface ISshInteractiveAuthenticator
{
	/// <summary>Holds the conversation with one client.</summary>
	/// <param name="conversation">The user and the way to ask. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the user passed. An exception fails
	/// the request.
	/// </returns>
	ValueTask<bool> AuthenticateAsync(ISshInteractiveConversation conversation, CancellationToken cancellationToken = default);
}
