// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// An authentication method of a client, such as <c>publickey</c> or one a package adds.
/// </summary>
/// <remarks>
/// <para>
/// An instance holds its own credentials, or what supplies them, and is asked for a secret only when it needs it. It can
/// serve several connections at once, so it keeps the state of one run in local variables.
/// </para>
/// <para>
/// The libraries run the methods of a connection in the caller's order, skipping those the server does not list. After
/// a partial success they go on with the server's new list, which is how a sequence of methods is completed.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5, 5.1 and 6.
/// </para>
/// </remarks>
public interface ISshClientAuthenticationMethod
{
	/// <summary>Gets the method name.</summary>
	/// <value>A registered name or <c>name@domain</c>. It does not change.</value>
	string Name { get; }

	/// <summary>Gets what the transport must protect before the method can run.</summary>
	/// <value>The libraries do not run the method on a transport that protects less.</value>
	SshTransportProtections RequiredProtection { get; }

	/// <summary>Gets the messages of the method, numbered 60 to 79.</summary>
	/// <value>Empty for a method that has none. The list does not change.</value>
	IReadOnlyList<SshMessageDeclaration> Messages { get; }

	/// <summary>Runs the method.</summary>
	/// <param name="context">The connection's side of the run. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask"/> that completes after the server answered the method's last request, or at once when the
	/// method has nothing to offer and sends none. The libraries read the outcome from the replies they passed on.
	/// </returns>
	/// <exception cref="SshException">
	/// Thrown when the method gives up. The libraries go on with the next method and report the failure when none
	/// succeeds. One with <see cref="SshException.DisconnectReason"/> set, for a server that broke the protocol, ends
	/// the connection with that reason instead.
	/// </exception>
	ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default);
}
