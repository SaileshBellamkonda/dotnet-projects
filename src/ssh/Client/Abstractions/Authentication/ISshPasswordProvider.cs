// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// Gives the passwords of the <c>password</c> method.
/// </summary>
/// <remarks>
/// <para>
/// A password is asked for when a request is about to be sent. The array a member returns passes to the caller, which
/// overwrites it with zeros once it has used it, so a provider returns a copy of anything it keeps. A password is never
/// logged. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4252 section 8.
/// </para>
/// </remarks>
public interface ISshPasswordProvider
{
	/// <summary>Gives the password of a user.</summary>
	/// <param name="request">The server and the user.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the password in an array of its own, or <see langword="null"/>
	/// when there is none, after which the method is not tried.
	/// </returns>
	ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default);

	/// <summary>Gives a new password when the server asks for one.</summary>
	/// <param name="request">The server, the user and the server's prompt.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the new password in an array of its own, or
	/// <see langword="null"/> when the password cannot be changed, after which the method fails.
	/// </returns>
	ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default);
}
