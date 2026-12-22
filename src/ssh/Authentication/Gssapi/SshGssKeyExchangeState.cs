// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The security context a GSS key exchange leaves for <c>gssapi-keyex</c>.
/// </summary>
/// <remarks>
/// <para>
/// A GSS key exchange method, a plugged-in one included, returns it in
/// <see cref="SshKeyExchangeResult.KeyExchangeState"/>. The connection keeps that of its first exchange and disposes it
/// when it ends.
/// </para>
/// <para>
/// Specification: RFC 4462 section 4.
/// </para>
/// </remarks>
public sealed class SshGssKeyExchangeState : IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="SshGssKeyExchangeState"/> class.</summary>
	/// <param name="context">The established context, which the new instance owns.</param>
	public SshGssKeyExchangeState(ISshGssContext context) => throw new NotImplementedException();

	/// <summary>Gets the context of the exchange.</summary>
	/// <value>An established context with integrity.</value>
	public ISshGssContext Context { get; } = null!;

#pragma warning disable CA1065 // The stub has no behaviour yet, so it throws.
	/// <inheritdoc/>
	public void Dispose() => throw new NotImplementedException();
#pragma warning restore CA1065
}
