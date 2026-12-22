// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The <c>gssapi-with-mic</c> method of a server.
/// </summary>
/// <remarks>
/// <para>
/// It takes the first mechanism of the request that it has, and lets the principal of the established context in as the
/// user that <see cref="ISshGssPrincipalMapper"/> returns. A client's error token ends the request without a failure
/// message.
/// </para>
/// <para>
/// Specification: RFC 4462 sections 3.1 to 3.9.
/// </para>
/// </remarks>
public sealed class SshGssapiWithMicServerMethod : ISshServerAuthenticationMethod
{
	/// <summary>Initializes a new instance of the <see cref="SshGssapiWithMicServerMethod"/> class.</summary>
	/// <param name="mechanisms">The mechanisms the server supports; at least one.</param>
	/// <param name="mapper">The policy that says which user a principal may log in as.</param>
	/// <param name="options">The settings; <see langword="null"/> uses the defaults.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="mechanisms"/> is empty.</exception>
	public SshGssapiWithMicServerMethod(
		IReadOnlyList<ISshGssMechanism> mechanisms,
		ISshGssPrincipalMapper mapper,
		SshGssapiServerOptions? options = null) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string Name => SshGssapiWithMicClientMethod.METHOD_NAME;

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection { get; }

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [];

	/// <inheritdoc/>
	public ValueTask<SshServerAuthenticationResult> AuthenticateAsync(ISshServerAuthenticationContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
