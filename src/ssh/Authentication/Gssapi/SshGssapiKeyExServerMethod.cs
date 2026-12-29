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
/// It is listed only when the first key exchange of the connection left a <see cref="SshGssKeyExchangeState"/>. It
/// refuses a request when that exchange left none, when
/// the integrity code is wrong and when <see cref="ISshGssPrincipalMapper"/> refuses the principal.
/// </para>
/// <para>
/// Specification: RFC 4462 section 4.
/// </para>
/// </remarks>
public sealed class SshGssapiKeyExServerMethod : ISshServerAuthenticationMethod
{
	private readonly ISshGssPrincipalMapper _mapper;

	/// <summary>Initializes a new instance of the <see cref="SshGssapiKeyExServerMethod"/> class.</summary>
	/// <param name="mapper">The policy that says which user a principal may log in as.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="mapper"/> is <see langword="null"/>.</exception>
	// Gap AUT-G18.
	public SshGssapiKeyExServerMethod(ISshGssPrincipalMapper mapper)
	{
		ArgumentNullException.ThrowIfNull(mapper);
		_mapper = mapper;
	}

	/// <inheritdoc/>
	public string Name => SshGssapiKeyExClientMethod.METHOD_NAME;

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection => SshTransportProtections.Integrity;

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [];

	/// <inheritdoc/>
	public bool IsAvailable(IDisposable? keyExchangeState) => keyExchangeState is SshGssKeyExchangeState;

	/// <inheritdoc/>
	public async ValueTask<SshServerAuthenticationResult> AuthenticateAsync(ISshServerAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		byte[] code = SshGssMessages.ReadField(context.RequestFields);

		return context.KeyExchangeState is SshGssKeyExchangeState state && state.Context.HasIntegrity
			&& state.Context.VerifyIntegrityCode(SshGssMessages.Covered(context, SshGssapiKeyExClientMethod.METHOD_NAME), code)
				? await SshGssMessages.AcceptAsync(_mapper, state.Context, context.UserName, cancellationToken).ConfigureAwait(false)
				: new SshServerAuthenticationResult();
	}
}
