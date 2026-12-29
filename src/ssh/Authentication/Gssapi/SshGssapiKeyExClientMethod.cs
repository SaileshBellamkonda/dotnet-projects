// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The <c>gssapi-keyex</c> method of a client, which authenticates with the context of the first key exchange.
/// </summary>
/// <remarks>
/// <para>
/// It sends nothing when the first key exchange of the connection left no <see cref="SshGssKeyExchangeState"/>, and is
/// tried at most once in a connection.
/// </para>
/// <para>
/// Specification: RFC 4462 section 4.
/// </para>
/// </remarks>
public sealed class SshGssapiKeyExClientMethod : ISshClientAuthenticationMethod
{
	/// <summary>The name of the method.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const string METHOD_NAME = "gssapi-keyex";

	/// <inheritdoc/>
	public string Name => METHOD_NAME;

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection => SshTransportProtections.ServerAuthentication;

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [];

	/// <inheritdoc/>
	public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (context.KeyExchangeState is not SshGssKeyExchangeState state || !state.Context.HasIntegrity || !state.TryBeginAuthentication())
		{
			return;
		}

		byte[] code = state.Context.ComputeIntegrityCode(SshGssMessages.Covered(context, METHOD_NAME));
		await context.SendRequestAsync(SshGssMessages.Field(code), cancellationToken).ConfigureAwait(false);
		await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
	}
}
