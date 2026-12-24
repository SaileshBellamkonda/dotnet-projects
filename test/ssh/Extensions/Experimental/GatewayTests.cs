// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Extensions.Experimental.Doubles;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

namespace GoldBull.Ssh.Extensions.Experimental;

/// <summary>
/// A client and a server of one name in one container, each with its own draft extensions. What one side turns on must
/// neither reach nor replace what the other does.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The listeners hold nothing; a server disposes them.")]
public sealed class GatewayTests : IDisposable
{
	private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly QueueListener _inbound = new();
	private readonly QueueListener _outbound = new();
	private readonly SshEcdsaPrivateKey _hostKey = TestKeys.Ecdsa();
	private readonly byte[] _ofTheServer = RandomNumberGenerator.GetBytes(32);
	private readonly byte[] _ofTheClient = RandomNumberGenerator.GetBytes(32);

	public GatewayTests() => _cts.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _cts.Token;

	public void Dispose()
	{
		_hostKey.Dispose();
		_cts.Dispose();
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-EXT-041")]
	public async Task PreAuthenticationOnBothSides_EachSideKeepsItsOwnRole(bool clientFirst)
	{
		await using LibraryServer upstream = await StartUpstreamAsync(_ofTheClient);
		await using Gateway gateway = await StartAsync(
			clientFirst,
			client => client.UsePreAuthentication(Ends.OWNER, options => options.Secret = _ofTheClient),
			server => server.UsePreAuthentication(Ends.OWNER, options => options.Secret = _ofTheServer));

		// Its server asks everyone for the proof with its own secret.
		await AssertRefusedWithoutAMessageAsync(null);
		await AssertRefusedWithoutAMessageAsync(_ofTheClient);
		await using LibraryClient holder = new(new QueueConnector(_inbound), builder => builder.UsePreAuthentication(Ends.OWNER, options => options.Secret = _ofTheServer));
		await using ISshConnection taken = await holder.ConnectAsync(Token);

		// Its client proves itself with the other secret, to a server that asks for it.
		await using ISshConnection made = await gateway.ConnectOutAsync(Token);
		Assert.Equal(Ends.USER, made.UserName);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-EXT-042")]
	public async Task PreAuthenticationOnTheServer_LeavesTheOwnClientPlain(bool clientFirst)
	{
		await using LibraryServer upstream = await LibraryServer.StartAsync(_outbound, [_hostKey], configure: null, Token);
		await using Gateway gateway = await StartAsync(
			clientFirst,
			client: null,
			server => server.UsePreAuthentication(Ends.OWNER, options => options.Secret = _ofTheServer));

		await using ISshConnection made = await gateway.ConnectOutAsync(Token);

		Assert.Equal(Ends.USER, made.UserName);
		await AssertRefusedWithoutAMessageAsync(null);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-EXT-042")]
	public async Task PreAuthenticationOnTheClient_LeavesTheOwnServerPlain(bool clientFirst)
	{
		await using LibraryServer upstream = await StartUpstreamAsync(_ofTheClient);
		await using Gateway gateway = await StartAsync(
			clientFirst,
			client => client.UsePreAuthentication(Ends.OWNER, options => options.Secret = _ofTheClient),
			server: null);

		await using LibraryClient plain = new(new QueueConnector(_inbound));
		await using ISshConnection taken = await plain.ConnectAsync(Token);
		await using ISshConnection made = await gateway.ConnectOutAsync(Token);

		Assert.Equal(Ends.USER, taken.UserName);
		Assert.Equal(Ends.USER, made.UserName);
	}

	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	[Trait("Case", "TC-EXT-043")]
	public async Task ServerPreference_IsSentByTheSideThatTurnedItOnOnly(bool clientFirst, bool onTheClient)
	{
		await using Gateway gateway = await StartAsync(
			clientFirst,
			client => Prefer(client, onTheClient),
			server => Prefer(server, !onTheClient));

		IReadOnlyList<string> ofTheServer = await ServerNamesAsync();
		IReadOnlyList<string> ofTheClient = await ClientNamesAsync(gateway);

		Assert.Equal(!onTheClient, ofTheServer.Contains("server-algs-s"));
		Assert.Equal(onTheClient, ofTheClient.Contains("server-algs-c"));
		Assert.DoesNotContain("server-algs-c", ofTheServer);
		Assert.DoesNotContain("server-algs-s", ofTheClient);
	}

	private static void Prefer<TBuilder>(TBuilder builder, bool on)
		where TBuilder : ISshBuilder
	{
		if (on)
		{
			builder.UseServerAlgorithmPreference(Ends.OWNER);
		}
	}

	private Task<Gateway> StartAsync(bool clientFirst, Action<ISshClientBuilder>? client, Action<ISshServerBuilder>? server) =>
		Gateway.StartAsync(clientFirst, _inbound, _outbound, _hostKey, client, server, Token);

	private Task<LibraryServer> StartUpstreamAsync(byte[] secret) => LibraryServer.StartAsync(
		_outbound,
		[_hostKey],
		builder => builder.UsePreAuthentication(Ends.OWNER, options => options.Secret = secret),
		Token);

	private async Task AssertRefusedWithoutAMessageAsync(byte[]? secret)
	{
		TappedCarrier? clientSide = null;
		QueueConnector connector = new(_inbound) { Wrap = carrier => clientSide = new TappedCarrier(carrier) };
		await using LibraryClient client = new(connector, builder =>
		{
			if (secret is not null)
			{
				builder.UsePreAuthentication(Ends.OWNER, options => options.Secret = secret);
			}
		});

		await Assert.ThrowsAsync<SshDisconnectedException>(() => client.ConnectAsync(Token));

		byte[] seen = clientSide!.CopySeen();
		Assert.Equal(seen.Length - 1, Array.IndexOf(seen, (byte)'\n'));
	}

	private async Task<IReadOnlyList<string>> ServerNamesAsync()
	{
		await using ScriptedPeer peer = new(_inbound.Connect());

		return await NamesAsync(peer);
	}

	private async Task<IReadOnlyList<string>> ClientNamesAsync(Gateway gateway)
	{
		Task<ISshConnection> connecting = gateway.ConnectOutAsync(Token);
		IReadOnlyList<string> names;

		await using (ScriptedPeer peer = new(Assert.IsType<InMemoryCarrier>(await _outbound.AcceptAsync(Token))))
		{
			names = await NamesAsync(peer);
		}

		await Assert.ThrowsAnyAsync<SshException>(() => connecting);

		return names;
	}

	private async Task<IReadOnlyList<string>> NamesAsync(ScriptedPeer peer)
	{
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);

		return SshKeyExchangeInit.Parse(await peer.ReadPacketAsync(Token)).KeyExchangeAlgorithms;
	}
}
