// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The <c>password</c> method of a client, with the password change a server can ask for.
/// </summary>
/// <remarks>
/// <para>
/// It runs only on a transport that encrypts and whose server proved a key the client accepted, and it sends a new
/// password only on one that also protects integrity. Every array it gets is overwritten with zeros once used, and no
/// password reaches a log or an exception. The prompt of a change request reaches the provider with its control
/// characters escaped. A server that keeps asking for a new password is given up on after
/// <see cref="SshClientAuthenticationOptions.MaximumPasswordChangeRounds"/> tries.
/// </para>
/// <para>
/// Specification: RFC 4252 section 8; RFC 4251 section 9.4.1.
/// </para>
/// </remarks>
public sealed class SshPasswordAuthenticationMethod : ISshClientAuthenticationMethod
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshPasswordAuthenticationMethod"/> class.
	/// </summary>
	/// <param name="provider">What gives the passwords.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="provider"/> is <see langword="null"/>.</exception>
	public SshPasswordAuthenticationMethod(ISshPasswordProvider provider) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string Name => "password";

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection { get; }

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [];

	/// <inheritdoc/>
	public ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
