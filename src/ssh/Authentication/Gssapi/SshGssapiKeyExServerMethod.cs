// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The <c>gssapi-keyex</c> method of a server.
/// </summary>
/// <remarks>
/// <para>
/// It refuses a request when the first key exchange of the connection left no <see cref="SshGssKeyExchangeState"/>, when
/// the integrity code is wrong and when <see cref="ISshGssPrincipalMapper"/> refuses the principal.
/// </para>
/// <para>
/// Specification: RFC 4462 section 4.
/// </para>
/// </remarks>
public sealed class SshGssapiKeyExServerMethod : ISshServerAuthenticationMethod
{
	/// <summary>Initializes a new instance of the <see cref="SshGssapiKeyExServerMethod"/> class.</summary>
	/// <param name="mapper">The policy that says which user a principal may log in as.</param>
	public SshGssapiKeyExServerMethod(ISshGssPrincipalMapper mapper) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string Name => SshGssapiKeyExClientMethod.METHOD_NAME;

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection { get; }

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [];

	/// <inheritdoc/>
	public ValueTask<SshServerAuthenticationResult> AuthenticateAsync(ISshServerAuthenticationContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
