// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Carriers.Proxy.Doubles;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>
/// Reaching a server through a SOCKS5 proxy. The test speaks for the proxy.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class Socks5CarrierTests : IDisposable
{
	private const byte NONE = 0;
	private const byte PASSWORD_METHOD = 2;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public Socks5CarrierTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	private static DnsEndPoint Server => new(PeerSshServer.HOST, 22);

	[Fact]
	[Trait("Case", "TC-SOCKS-024")]
	public async Task NoAcceptableMethod_ClosesAndFails()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connector(proxy).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadGreetingAsync(Token);

		await end.SendAsync([5, 0xff], Token);

		SshCarrierException failed = await Assert.ThrowsAnyAsync<SshCarrierException>(() => connect);
		Assert.Equal(SshSocks5CarrierConnector.LAYER_NAME, failed.Layer);
		Assert.Empty(await end.ReadToCloseAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-025")]
	public async Task ServerName_IsSentToTheProxyAndTheIdentificationFollows()
	{
		ScriptedProxy proxy = new();
		await using PeerSshServer server = new();
		Task<ISshCarrier> connect = Connector(proxy).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadGreetingAsync(Token);
		await end.SendAsync([5, NONE], Token);

		(string host, int port) = await end.ReadConnectByNameAsync(Token);
		await end.SendReplyAsync(0, Token);
		await using ISshCarrier carrier = await connect;

		Assert.Equal(PeerSshServer.HOST, host);
		Assert.Equal(22, port);
		Task<SshTransport> transport = SshTransport.ConnectAsync(carrier, server.ClientOptions(), Token).AsTask();
		Assert.Equal("SSH-2.0-", await end.ReadTextAsync(8, Token));
		Assert.Equal(ScriptedProxy.Address, Assert.Single(proxy.Targets));
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-026")]
	public async Task FailureReply_FailsNamingTheProxyAndSendsNoSshByte()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connector(proxy).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadGreetingAsync(Token);
		await end.SendAsync([5, NONE], Token);
		await end.ReadConnectByNameAsync(Token);

		await end.SendReplyAsync(5, Token);

		SshCarrierException failed = await Assert.ThrowsAnyAsync<SshCarrierException>(() => connect);
		Assert.Equal(SshSocks5CarrierConnector.LAYER_NAME, failed.Layer);
		Assert.Empty(await end.ReadToCloseAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-027")]
	public async Task PasswordMethod_IsOfferedWithCredentialsOnlyAndNothingIsLogged()
	{
		RecordingLogger logger = new();
		ScriptedProxy without = new();
		Task<ISshCarrier> first = Connector(without, logger: logger).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier firstEnd = await without.AcceptAsync(Token);
		Assert.DoesNotContain(PASSWORD_METHOD, await firstEnd.ReadGreetingAsync(Token));
		await firstEnd.SendAsync([5, NONE], Token);
		await firstEnd.ReadConnectByNameAsync(Token);
		await firstEnd.SendReplyAsync(0, Token);
		await using ISshCarrier plain = await first;

		ScriptedProxy with = new();
		Task<ISshCarrier> second = Connector(with, new NetworkCredential("alice", "s3cret-word"), logger).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier secondEnd = await with.AcceptAsync(Token);
		Assert.Contains(PASSWORD_METHOD, await secondEnd.ReadGreetingAsync(Token));
		await secondEnd.SendAsync([5, PASSWORD_METHOD], Token);
		Assert.Equal([1, 5, .. "alice"u8, 11, .. "s3cret-word"u8], await secondEnd.ReadAsync(19, Token));
		await secondEnd.SendAsync([1, 0], Token);
		await secondEnd.ReadConnectByNameAsync(Token);
		await secondEnd.SendReplyAsync(0, Token);
		await using ISshCarrier authenticated = await second;

		Assert.DoesNotContain("s3cret-word", logger.Text, StringComparison.Ordinal);
	}

	public void Dispose() => _timeout.Dispose();

	private static SshSocks5CarrierConnector Connector(ScriptedProxy proxy, NetworkCredential? credential = null, RecordingLogger? logger = null) =>
		new(new SshSocks5ProxyOptions { Proxy = ScriptedProxy.Address, Credential = credential, Logger = logger }, proxy);
}
