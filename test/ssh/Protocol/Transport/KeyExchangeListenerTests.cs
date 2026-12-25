// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>What is told of each key exchange, for those who count them.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KeyExchangeListenerTests
{
	[Fact]
	[Trait("Case", "TC-SRVTEL-002")]
	public async Task EachCompletedExchange_IsToldOnce_WithItsAlgorithms()
	{
		ConcurrentQueue<SshNegotiatedAlgorithms> told = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.KeyExchangeListener = told.Enqueue;
		await using PeerSession session = new();

		await using SshTransport transport = await session.ConnectServerAsync(options);
		Assert.Same(transport.Algorithms, Assert.Single(told));

		await session.RekeyAsync(sutIsServer: true);
		// A message after the new keys: reading it means the exchange is over on this side.
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		_ = await transport.ReceiveAsync(session.Token);

		Assert.Equal(2, told.Count);
		Assert.Same(transport.Algorithms, told.Last());
	}
}
