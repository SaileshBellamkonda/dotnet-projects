// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>The server transport takes its KEXINIT, exchange hash and host key signature from an authority.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 sections 7.1, 7.2 and 8.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServerKeyExchangeAuthorityTests
{
	// The host key is the authority's: the transport is given none, and still completes the first exchange and a later
	// one, where the session identifier stays the hash of the first (RFC 4253 section 7.2).
	[Fact]
	[Trait("Case", "TC-KEX-042")]
	public async Task Handshake_AndRekey_RunThroughTheAuthority()
	{
		RecordingAuthority authority = new(new SshServerKeyExchangeAuthority(PeerSession.ServerOptions()));
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.HostKeys = [];
		options.KeyExchangeAuthority = authority;
		await using PeerSession session = new();

		await using SshTransport transport = await session.ConnectServerAsync(options);
		byte[] first = transport.SessionId.ToArray();

		Assert.Equal(1, authority.Offered);
		Assert.Equal(first, Assert.Single(authority.Hashes));
		Assert.Equal(first, authority.SessionId.ToArray());

		await session.RekeyAsync(sutIsServer: true);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		_ = await transport.ReceiveAsync(session.Token);

		Assert.Equal(2, authority.Offered);
		Assert.Equal(2, authority.Hashes.Count);
		Assert.NotEqual(authority.Hashes[0], authority.Hashes[1]);
		Assert.Equal(first, transport.SessionId.ToArray());
		Assert.Equal(first, authority.SessionId.ToArray());
	}

	// An exchange is only run against a KEXINIT the authority itself built, and each one once.
	[Fact]
	[Trait("Case", "TC-KEX-043")]
	public async Task Run_WithoutOwnKexInit_IsRefused()
	{
		SshServerKeyExchangeAuthority authority = new(PeerSession.ServerOptions());
		SshServerKeyExchangeRequest request = new()
		{
			ClientIdentification = "SSH-2.0-a"u8.ToArray(),
			ServerIdentification = "SSH-2.0-b"u8.ToArray(),
			ClientInit = ReadOnlyMemory<byte>.Empty,
		};

		await Assert.ThrowsAsync<InvalidOperationException>(
			async () => await authority.RunAsync(request, new NoChannel(), TestContext.Current.CancellationToken));
	}

	private sealed class RecordingAuthority(ISshServerKeyExchangeAuthority inner) : ISshServerKeyExchangeAuthority
	{
		public int Offered { get; private set; }

		public List<byte[]> Hashes { get; } = [];

		public ReadOnlyMemory<byte> SessionId => inner.SessionId;

		public ReadOnlyMemory<byte> CreateKexInit()
		{
			Offered++;

			return inner.CreateKexInit();
		}

		public async ValueTask<SshKeyExchangeResult> RunAsync(
			SshServerKeyExchangeRequest request,
			ISshKeyExchangeChannel channel,
			CancellationToken cancellationToken = default)
		{
			SshKeyExchangeResult result = await inner.RunAsync(request, channel, cancellationToken);
			Hashes.Add(result.ExchangeHash.ToArray());

			return result;
		}
	}

	private sealed class NoChannel : ISshKeyExchangeChannel
	{
		public ValueTask SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
