// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Tunnels.Tcp.Doubles;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// That a server connects and listens only where its policies have judged: a name is resolved once, before them, and
/// one that does not resolve leads nowhere.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 7.1 and 7.2.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JudgedAddressTests : IDisposable
{
	// The top level domain that never resolves (RFC 6761 section 6.4).
	private const string UNKNOWN_NAME = "nowhere.invalid";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ConcurrentQueue<SshForwardingContext> _judged = new();

	public JudgedAddressTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-POLICY-011")]
	public async Task TargetNameThatDoesNotResolve_IsJudgedWithoutAnAddressAndNotConnectedTo()
	{
		RecordingConnector connector = new();
		await using ForwardingServer server = ForwardingServer.Create(scope =>
		{
			ForwardingServer.With(connector, allow: false)(scope);
			Record(scope);
		});
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(() => connection
			.OpenTcpConnectionAsync(new SshForwardingEndpoint(UNKNOWN_NAME, 80), new SshForwardingEndpoint("127.0.0.1", 50000), Token)
			.AsTask());

		Assert.Equal(SshChannelOpenFailureReason.ConnectFailed, refused.FailureReason);
		Assert.Null(Assert.Single(_judged).ResolvedAddress);
		Assert.Empty(connector.Targets);
	}

	// The empty address and localhost stand for more than one address each; a rule is shown one that says which kind.
	[Theory]
	[InlineData("", "0.0.0.0")]
	[InlineData("localhost", "127.0.0.1")]
	[InlineData("LocalHost", "127.0.0.1")]
	[Trait("Case", "TC-POLICY-013")]
	public async Task ListenOnANameOfAFamilyOfAddresses_IsJudgedByOneAndBoundAsAsked(string address, string judged)
	{
		RecordingListenerFactory listener = new();

		Assert.True(await ListenAsync(listener, address));

		Assert.Equal(IPAddress.Parse(judged), Assert.Single(_judged).ResolvedAddress);
		Assert.Equal(address, Assert.Single(listener.Bindings).Address);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-013")]
	public async Task ListenOnAName_BindsTheAddressThatWasJudged()
	{
		RecordingListenerFactory listener = new();
		string name = Dns.GetHostName();

		Assert.True(await ListenAsync(listener, name));

		SshForwardingContext judged = Assert.Single(_judged);
		Assert.Equal(name, judged.Endpoint.Address);
		Assert.NotNull(judged.ResolvedAddress);
		Assert.Equal(judged.ResolvedAddress.ToString(), Assert.Single(listener.Bindings).Address);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-013")]
	public async Task ListenOnANameThatDoesNotResolve_IsRefused()
	{
		RecordingListenerFactory listener = new();

		Assert.False(await ListenAsync(listener, UNKNOWN_NAME));

		Assert.Null(Assert.Single(_judged).ResolvedAddress);
		Assert.Empty(listener.Bindings);
	}

	// A server that nothing allows to forward asks no name server about what a client sends.
	[Fact]
	[Trait("Case", "TC-POLICY-013")]
	public async Task ListenWithoutAPolicyThatCouldAllowIt_LooksNoNameUp()
	{
		string name = $"{Guid.NewGuid():N}.invalid";
		RecordingListenerFactory listener = new();
		using NameLookups lookups = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.With(listener, allow: false));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector, tcpForwarding: false);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshRequestReply reply = await connection.SendGlobalRequestAsync(Wire.Listen(name, 8080), Token);

		Assert.False(reply.Succeeded);
		Assert.False(lookups.Asked(name));
	}

	public void Dispose() => _timeout.Dispose();

	private void Record(ISshForwardingBuilder scope) => ForwardingServer.Allow(context =>
	{
		_judged.Enqueue(context);

		return true;
	})(scope);

	private async Task<bool> ListenAsync(RecordingListenerFactory listener, string address)
	{
		await using ForwardingServer server = ForwardingServer.Create(scope =>
		{
			ForwardingServer.With(listener, allow: false)(scope);
			Record(scope);
		});
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector, tcpForwarding: false);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		return (await connection.SendGlobalRequestAsync(Wire.Listen(address, 8080), Token)).Succeeded;
	}
}
