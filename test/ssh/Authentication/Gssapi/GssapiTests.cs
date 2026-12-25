// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Security;
using System.Security.Principal;

using GoldBull.Ssh.Authentication.Gssapi.Doubles;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>The <c>gssapi-with-mic</c> method of a client (RFC 4462 sections 3 and 7).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class GssapiTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public GssapiTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-GSSAPI-002")]
	public async Task Authentication_WithIntegrity_Succeeds()
	{
		SshGssapiWithMicClientMethod client = new([new GssMechanismDouble()]);
		SshGssapiWithMicServerMethod server = new([new GssMechanismDouble()], new MapperDouble());

		Linked linked = await MethodLink.RunAsync(client, server, Token);

		Assert.Equal(SshServerAuthenticationDecision.Accepted, linked.Result.Decision);
		Assert.Equal(GssNumbers.RESPONSE, linked.FromServer[0].Number);
		Assert.Equal(Oids.KerberosV5, ReadString(linked.FromServer[0]));
		SshMessage last = linked.FromClient[^1];
		Assert.Equal(GssNumbers.MIC, last.Number);
		Assert.Equal(GssContextDouble.Code(MethodContext.CoveredBytes("gssapi-with-mic")), ReadString(last));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-007")]
	public async Task Kerberos_IsAskedForByName_AndNoOtherPackageIsTried()
	{
		PlatformDouble available = new();
		await MethodLink.RunAsync(
			new SshGssapiWithMicClientMethod([new SshKerberosMechanism(available)]),
			new SshGssapiWithMicServerMethod([new GssMechanismDouble()], new MapperDouble()),
			Token);
		Assert.Equal("Kerberos", Assert.Single(available.ClientOptions).Package);
		PlatformDouble unavailable = new(new GssScript { ClientError = new SshGssError { Message = "The package is not available." } });

		await Assert.ThrowsAsync<SshException>(() => OfferAsync(new SshGssapiWithMicClientMethod([new SshKerberosMechanism(unavailable)])));

		Assert.Equal("Kerberos", Assert.Single(unavailable.ClientOptions).Package);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-008")]
	public async Task TargetName_IsTheHostBasedName()
	{
		GssMechanismDouble mechanism = new();

		await OfferAsync(new SshGssapiWithMicClientMethod([mechanism]));

		Assert.Equal("host@server.example.com", Assert.Single(mechanism.ClientOptions).TargetName);

		// The negotiate API of .NET takes the service principal name of that host based name.
		PlatformDouble platform = new();
		await OfferAsync(new SshGssapiWithMicClientMethod([new SshKerberosMechanism(platform)]));
		Assert.Equal("host/server.example.com", Assert.Single(platform.ClientOptions).TargetName);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-009")]
	public async Task RejectedTargetName_FailsTheMethod_WithoutASecondForm()
	{
		GssMechanismDouble mechanism = new(new GssScript { ClientError = new SshGssError { Message = "The name is not known." } });
		SshGssapiWithMicClientMethod method = new([mechanism]);
		ClientContext context = new(method.Messages);

		SshException failure = await Assert.ThrowsAsync<SshException>(() => method.AuthenticateAsync(context, Token).AsTask());

		Assert.Single(mechanism.ClientOptions);
		// The first step failed, so no request is left without an answer and the next method can run.
		Assert.Empty(context.Sent);
		Assert.Null(failure.DisconnectReason);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-010")]
	public async Task TargetName_OfAnAlias_IsTheNameAsGiven()
	{
		GssMechanismDouble mechanism = new();

		await OfferAsync(new SshGssapiWithMicClientMethod([mechanism]), "alias.example.com");

		Assert.Equal("host@alias.example.com", Assert.Single(mechanism.ClientOptions).TargetName);
	}

	[Theory]
	[InlineData("192.0.2.1")]
	[InlineData("2001:db8::1")]
	[Trait("Case", "TC-GSSAPI-011")]
	public async Task Address_WithNoServerName_SendsNothing(string hostName)
	{
		GssMechanismDouble mechanism = new();
		SshGssapiWithMicClientMethod method = new([mechanism]);
		ClientContext context = new(method.Messages) { HostName = hostName };

		await method.AuthenticateAsync(context, Token);

		Assert.Empty(context.Sent);
		Assert.Empty(mechanism.ClientOptions);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-012")]
	public async Task ChannelBindings_ArePassedOnNeitherSide()
	{
		PlatformDouble client = new();
		PlatformDouble server = new();

		await MethodLink.RunAsync(
			new SshGssapiWithMicClientMethod([new SshKerberosMechanism(client)]),
			new SshGssapiWithMicServerMethod([new SshKerberosMechanism(server)], new MapperDouble()),
			Token);

		Assert.Null(Assert.Single(client.ClientOptions).Binding);
		NegotiateAuthenticationServerOptions accepted = Assert.Single(server.ServerOptions);
		Assert.Null(accepted.Binding);
		Assert.Equal("Kerberos", accepted.Package);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-013")]
	public async Task Defaults_RequestIntegrity_AndNeitherDelegationNorMutualAuthentication()
	{
		PlatformDouble platform = new();

		await OfferAsync(new SshGssapiWithMicClientMethod([new SshKerberosMechanism(platform)]));

		NegotiateAuthenticationClientOptions options = Assert.Single(platform.ClientOptions);
		Assert.Equal(ProtectionLevel.Sign, options.RequiredProtectionLevel);
		Assert.NotEqual(TokenImpersonationLevel.Delegation, options.AllowedImpersonationLevel);
		Assert.False(options.RequireMutualAuthentication);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-014")]
	public async Task Delegation_WhenSet_IsRequested()
	{
		PlatformDouble platform = new();

		await OfferAsync(new SshGssapiWithMicClientMethod(
			[new SshKerberosMechanism(platform)],
			new SshGssapiClientOptions { DelegateCredentials = true }));

		Assert.Equal(TokenImpersonationLevel.Delegation, Assert.Single(platform.ClientOptions).AllowedImpersonationLevel);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-015")]
	public async Task EmptyLastToken_IsNotSent()
	{
		Linked linked = await LinkAsync(new GssScript());

		Assert.Equal([GssNumbers.REQUEST, GssNumbers.TOKEN, GssNumbers.TOKEN, GssNumbers.MIC], linked.FromClient.Select(static sent => sent.Number));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-016")]
	public async Task LastToken_GoesBeforeTheMic()
	{
		Linked linked = await LinkAsync(new GssScript { Rounds = 1, ClientCompletesWithToken = true });

		Assert.Equal([GssNumbers.REQUEST, GssNumbers.TOKEN, GssNumbers.MIC], linked.FromClient.Select(static sent => sent.Number));
		Assert.Equal("c1"u8.ToArray(), ReadString(linked.FromClient[1]));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-017")]
	public async Task ContextWithoutIntegrity_EndsWithTheCompletionMessage()
	{
		GssScript script = new() { Integrity = false };
		SshGssapiWithMicClientMethod client = new([new GssMechanismDouble(script)]);
		SshGssapiWithMicServerMethod server = new(
			[new GssMechanismDouble(script)],
			new MapperDouble(),
			new SshGssapiServerOptions { RequireIntegrity = false });

		Linked linked = await MethodLink.RunAsync(client, server, Token);

		Assert.Equal(GssNumbers.EXCHANGE_COMPLETE, linked.FromClient[^1].Number);
		Assert.Equal(SshServerAuthenticationDecision.Accepted, linked.Result.Decision);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-007")]
	public async Task PlatformKerberos_WithNoWayToTheTarget_FailsAndSendsNothing()
	{
		SshKerberosMechanism kerberos = new();
		SshGssapiWithMicClientMethod method = new([kerberos], new SshGssapiClientOptions { ServerName = "no-such-host.invalid" });
		ClientContext context = new(method.Messages);

		await Assert.ThrowsAsync<SshException>(() => method.AuthenticateAsync(context, Token).AsTask());
		using ISshGssContext server = kerberos.CreateServerContext();
		SshGssStep step = server.ProcessToken("not a token"u8);

		Assert.Empty(context.Sent);
		Assert.NotNull(step.Error);
		Assert.False(server.IsCompleted);
		Assert.Null(server.PeerName);
		Assert.Throws<InvalidOperationException>(() => server.ComputeIntegrityCode("data"u8));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-030")]
	public async Task Client_GivesTheRequestUpAtTheEleventhToken()
	{
		SshGssapiWithMicClientMethod method = new([new GssMechanismDouble(new GssScript { Rounds = 100 })]);
		ClientContext context = new(method.Messages);
		Task run = method.AuthenticateAsync(context, Token).AsTask();
		await context.NextAsync(run, Token);
		context.Reply(GssNumbers.RESPONSE, new PeerDataWriter().WriteString(Oids.KerberosV5));

		for (int round = 1; round <= 10; round++)
		{
			Assert.Equal(GssNumbers.TOKEN, (await context.NextAsync(run, Token)).Number);
			context.Reply(GssNumbers.TOKEN, new PeerDataWriter().WriteString($"s{round}"));
		}

		await Assert.ThrowsAsync<SshException>(() => run);
		Assert.True(context.Abandoned);
	}

	private static byte[] ReadString(SshMessage message) => new PeerDataReader(message.Body).ReadString().ToArray();

	private Task<Linked> LinkAsync(GssScript script) => MethodLink.RunAsync(
		new SshGssapiWithMicClientMethod([new GssMechanismDouble(script)]),
		new SshGssapiWithMicServerMethod([new GssMechanismDouble(script)], new MapperDouble()),
		Token);

	/// <summary>Runs the method to its first token or its failure, with a server that takes Kerberos.</summary>
	private async Task OfferAsync(SshGssapiWithMicClientMethod method, string hostName = "server.example.com")
	{
		using CancellationTokenSource abandoned = CancellationTokenSource.CreateLinkedTokenSource(Token);
		ClientContext context = new(method.Messages) { HostName = hostName };
		Task run = method.AuthenticateAsync(context, abandoned.Token).AsTask();
		Assert.Equal(GssNumbers.REQUEST, (await context.NextAsync(run, Token)).Number);

		context.Reply(GssNumbers.RESPONSE, new PeerDataWriter().WriteString(Oids.KerberosV5));
		Assert.Equal(GssNumbers.TOKEN, (await context.NextAsync(run, Token)).Number);

		await abandoned.CancelAsync();
		await run.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}
}
