// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Authentication;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// An authentication method of a server, such as <c>publickey</c> or one a package adds.
/// </summary>
/// <remarks>
/// <para>
/// It serves all connections at once, so it keeps the state of one run in local variables. A method says whether its
/// request passed; which methods a user needs is the <see cref="ISshAuthenticationPolicy"/>'s matter.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5, 5.1 and 6.
/// </para>
/// </remarks>
public interface ISshServerAuthenticationMethod
{
	/// <summary>Gets the method name.</summary>
	/// <value>A registered name or <c>name@domain</c>, never <c>none</c>. It does not change.</value>
	string Name { get; }

	/// <summary>Gets what the transport must protect before the method is offered or run.</summary>
	/// <value>The libraries fail a request on a transport that protects less.</value>
	SshTransportProtections RequiredProtection { get; }

	/// <summary>Says whether the method can be used on a connection.</summary>
	/// <param name="keyExchangeState">
	/// What the first key exchange of the connection left, such as a GSS-API context; <see langword="null"/> when it left
	/// nothing. It is only looked at, never disposed.
	/// </param>
	/// <returns>
	/// <see langword="true"/> by default. A method that returns <see langword="false"/> is not listed, and a request for
	/// it fails.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Specification: RFC 4462 section 4.
	/// </para>
	/// </remarks>
	bool IsAvailable(IDisposable? keyExchangeState) => true;

	/// <summary>Gets the messages of the method, numbered 60 to 79.</summary>
	/// <value>Empty for a method that has none. The list does not change.</value>
	IReadOnlyList<SshMessageDeclaration> Messages { get; }

	/// <summary>Handles one authentication request.</summary>
	/// <param name="context">The connection's side of the run. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. It is cancelled when the
	/// client abandons the request, leaves or takes too long.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the result. An exception fails the request.</returns>
	ValueTask<SshServerAuthenticationResult> AuthenticateAsync(ISshServerAuthenticationContext context, CancellationToken cancellationToken = default);
}
