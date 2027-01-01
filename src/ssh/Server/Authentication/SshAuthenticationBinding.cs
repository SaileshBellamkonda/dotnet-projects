// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ssh.Protocol.Middleware;
using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>What an authentication is bound to; whoever runs it decides these, never the peer or its protocol side.</summary>
/// <remarks>Specification: RFC 4252 sections 7 and 9; RFC 4253 section 7.2.</remarks>
/// <param name="ReportedRemoteEndPoint">The client's address as it was reported.</param>
/// <param name="Registry">The algorithms and restrictions of the connection.</param>
/// <param name="Protection">What the keys in use protect now.</param>
/// <param name="SessionId">The session identifier.</param>
/// <param name="KeyExchangeState">What the first key exchange kept for a method.</param>
/// <param name="AccountLogin">The login of the connection to an account, for a server with operating system accounts.</param>
internal sealed record SshAuthenticationBinding(
	EndPoint? ReportedRemoteEndPoint,
	ISshRegistry Registry,
	Func<SshTransportProtections> Protection,
	ReadOnlyMemory<byte> SessionId,
	IDisposable? KeyExchangeState,
	ISshAccountLogin? AccountLogin = null)
{
	/// <summary>
	/// Gets the custom slot of a login, asked after the built-in checks and before an account session is opened.
	/// </summary>
	/// <value><see langword="null"/> passes every login.</value>
	public Func<SshAuthenticatedUser, CancellationToken, ValueTask<SshMiddlewareResult>>? PassLogin { get; init; }
}
