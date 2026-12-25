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
	private int _used;

	/// <summary>Initializes a new instance of the <see cref="SshGssKeyExchangeState"/> class.</summary>
	/// <param name="context">The established context, which the new instance owns.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
	public SshGssKeyExchangeState(ISshGssContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		Context = context;
	}

	/// <summary>Gets the context of the exchange.</summary>
	/// <value>An established context with integrity.</value>
	public ISshGssContext Context { get; }

	/// <inheritdoc/>
	public void Dispose() => Context.Dispose();

	// RFC 4462 section 4: a client tries gssapi-keyex once in a connection, and the state is one per connection.
	internal bool TryBeginAuthentication() => Interlocked.Exchange(ref _used, 1) == 0;
}
