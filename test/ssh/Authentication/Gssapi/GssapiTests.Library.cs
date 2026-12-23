// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Authentication.Gssapi.Doubles;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>What the client and server libraries do around the methods (RFC 4252, RFC 4462 sections 3 and 4).</summary>
public sealed partial class GssapiTests
{
	private const string KDC_HOST = "GOLDBULL_SSH_KDC_HOST";

	[Fact]
	[Trait("Case", "TC-GSSAPI-001")]
	public async Task Server_WithoutThePackage_NeitherListsNorRunsTheMethod()
	{
		await using GssServerHost host = await GssServerHost.StartAsync(static _ => { }, Token);
		SshTransport client = await host.ConnectAsync(Token);

		SshMessage listed = await RequestAsync(client, "none", []);
		SshMessage refused = await RequestAsync(client, "gssapi-with-mic", OidList(Oids.KerberosV5));

		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, listed.Number);
		IReadOnlyList<string> methods = SshAuthenticationMessages.ParseFailure(listed).Methods;
		Assert.DoesNotContain("gssapi-with-mic", methods);
		Assert.DoesNotContain("gssapi-keyex", methods);
		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, refused.Number);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-005")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The private key owns the key it is given.")]
	public async Task Client_SendsOneRequestForEachPreferenceLevel()
	{
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		await using GssPeerServer server = new();

		await server.ConnectAsync(
			static _ => SshAuthenticationMessages.Failure(["gssapi-with-mic", "publickey"], partialSuccess: false),
			Token,
			new SshGssapiWithMicClientMethod([new GssMechanismDouble()]),
			new SshPublicKeyAuthenticationMethod(key),
			new SshGssapiWithMicClientMethod([new GssMechanismDouble(oid: Oids.Other)]));

		string[] sent = [.. server.Requests
			.Where(static request => request.MethodName != "none")
			.Select(static request => request.MethodName == "publickey" ? "publickey" : Convert.ToHexString(request.MethodFields.Span))];
		Assert.Equal(
			[Convert.ToHexString(OidList(Oids.KerberosV5)), "publickey", Convert.ToHexString(OidList(Oids.Other))],
			sent.Distinct());
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-029")]
	public async Task Server_IgnoresUnimplementedForItsErrorMessage()
	{
		GssMechanismDouble mechanism = new(new GssScript { ServerError = new SshGssError { Message = "No key." } });
		await using GssServerHost host = await GssServerHost.StartAsync(
			builder => builder.AddAuthenticationMethod(GssServerHost.OWNER, new SshGssapiWithMicServerMethod([mechanism], new MapperDouble())),
			Token);
		SshTransport client = await host.ConnectAsync(Token);
		Assert.Equal(GssNumbers.RESPONSE, (await RequestAsync(client, "gssapi-with-mic", OidList(Oids.KerberosV5))).Number);
		await client.SendAsync(new SshMessage(GssNumbers.TOKEN, Data("c1"u8).ToArray()), Token);
		Assert.Equal(GssNumbers.ERROR, (await client.ReceiveAsync(Token)).Number);
		Assert.Equal(GssNumbers.ERRTOK, (await client.ReceiveAsync(Token)).Number);
		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, (await client.ReceiveAsync(Token)).Number);

		await client.SendAsync(new SshMessage(SshMessageNumbers.UNIMPLEMENTED, new PeerDataWriter().WriteUInt32(4).ToArray()), Token);

		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, (await RequestAsync(client, "none", [])).Number);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-031")]
	public async Task FailedAttempts_CountTowardTheLimit()
	{
		await using GssServerHost host = await GssServerHost.StartAsync(
			static builder =>
			{
				builder.AddAuthenticationMethod(GssServerHost.OWNER, new SshGssapiWithMicServerMethod([new GssMechanismDouble()], new MapperDouble()));
				builder.ConfigureTransport(static transport => transport.UpdateLimits(GssServerHost.OWNER, static limits => limits.MaximumAuthenticationAttempts = 3));
			},
			Token);
		SshTransport client = await host.ConnectAsync(Token);
		int answered = 0;

		SshDisconnectedException end = await Assert.ThrowsAsync<SshDisconnectedException>(async () =>
		{
			for (int attempt = 0; attempt < 4; attempt++)
			{
				Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, (await RequestAsync(client, "gssapi-with-mic", OidList(Oids.Unknown))).Number);
				answered++;
			}
		});

		Assert.Equal(3, answered);
		Assert.Equal(SshDisconnectReason.NoMoreAuthMethodsAvailable, end.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-032")]
	public async Task MethodMessage_WithNoMethodRunning_Disconnects()
	{
		await using GssServerHost host = await GssServerHost.StartAsync(
			static builder => builder.AddAuthenticationMethod(
				GssServerHost.OWNER,
				new SshGssapiWithMicServerMethod([new GssMechanismDouble()], new MapperDouble())),
			Token);
		SshTransport client = await host.ConnectAsync(Token);

		await client.SendAsync(new SshMessage(GssNumbers.TOKEN, Data("c1"u8).ToArray()), Token);

		await AssertProtocolErrorAsync(client);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-033")]
	public async Task MechanismCount_PastTheRequest_Disconnects()
	{
		GssMechanismDouble mechanism = new();
		await using GssServerHost host = await GssServerHost.StartAsync(
			builder => builder.AddAuthenticationMethod(GssServerHost.OWNER, new SshGssapiWithMicServerMethod([mechanism], new MapperDouble())),
			Token);
		SshTransport client = await host.ConnectAsync(Token);
		byte[] fields = new PeerDataWriter().WriteUInt32(uint.MaxValue).WriteString(Oids.KerberosV5).ToArray();

		await client.SendAsync(Request("gssapi-with-mic", fields), Token);

		await AssertProtocolErrorAsync(client);
		Assert.Empty(mechanism.ServerContexts);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-038")]
	public async Task KeyEx_IsTriedOnce()
	{
		GssMechanismDouble mechanism = new(new GssScript { Rounds = 1 });
		await using GssPeerServer server = new(GssRegistration.Preferred(mechanism));
		int answered = 0;

		// A partial success makes the client read the list again, which names the method again.
		await server.ConnectAsync(
			request => SshAuthenticationMessages.Failure(["gssapi-keyex"], partialSuccess: answered++ == 0),
			Token,
			new SshGssapiKeyExClientMethod());

		Assert.Single(server.Requests, static request => request.MethodName == "gssapi-keyex");
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-039")]
	public async Task RealKdc_AuthenticatesBothWays()
	{
		string? name = Environment.GetEnvironmentVariable(KDC_HOST);
		Assert.SkipWhen(string.IsNullOrEmpty(name), $"No test KDC: {KDC_HOST} does not name the host of its service principal.");
		SshKerberosMechanism kerberos = new();
		await using TransportPair pair = new();
		SshGssapiWithMicClientMethod withMic = new([kerberos], new SshGssapiClientOptions { ServerName = name });
		SshGssapiWithMicServerMethod server = new([kerberos], new FirstUser());

		Linked linked = await MethodLink.RunAsync(withMic, server, Token, user: string.Empty);
		(SshTransport client, SshTransport accepted) = await pair.ConnectAsync(GssRegistration.Preferred(kerberos), Token);
		Linked keyex = await MethodLink.RunAsync(
			new SshGssapiKeyExClientMethod(),
			new SshGssapiKeyExServerMethod(new FirstUser()),
			Token,
			user: string.Empty,
			clientState: client.KeyExchangeState,
			serverState: accepted.KeyExchangeState);

		Assert.Equal(SshServerAuthenticationDecision.Accepted, linked.Result.Decision);
		Assert.Equal(SshServerAuthenticationDecision.Accepted, keyex.Result.Decision);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-GSSAPI-035")]
	public async Task Server_ListsKeyEx_OnlyAfterAGssExchange(bool gssExchange)
	{
		GssMechanismDouble mechanism = new(new GssScript { Rounds = 1 });
		await using GssServerHost host = await GssServerHost.StartAsync(
			builder =>
			{
				builder.ConfigureAlgorithms(GssRegistration.Preferred(mechanism));
				builder.AddAuthenticationMethod(GssServerHost.OWNER, new SshGssapiKeyExServerMethod(new MapperDouble()));
				builder.AddAuthenticationMethod(GssServerHost.OWNER, new SshGssapiWithMicServerMethod([mechanism], new MapperDouble()));
			},
			Token);
		SshTransport client = await host.ConnectAsync(Token, gssExchange ? GssRegistration.Preferred(mechanism) : null);

		IReadOnlyList<string> methods = SshAuthenticationMessages.ParseFailure(await RequestAsync(client, "none", [])).Methods;

		Assert.Contains("gssapi-with-mic", methods);
		Assert.Equal(gssExchange, methods.Contains("gssapi-keyex"));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-028")]
	public async Task Client_AfterItsErrorToken_GoesOnWithTheNextMethod()
	{
		GssMechanismDouble served = new();
		await using GssServerHost host = await GssServerHost.StartAsync(
			builder => builder.AddAuthenticationMethod(GssServerHost.OWNER, new SshGssapiWithMicServerMethod([served], new MapperDouble())),
			Token);
		GssScript failing = new() { ClientError = new SshGssError { Message = "The reply is not for this ticket." }, ClientTokensBeforeError = 1 };

		ISshConnection connection = await host.LogInAsync(
			Token,
			new SshGssapiWithMicClientMethod([new GssMechanismDouble(failing)]),
			new SshGssapiWithMicClientMethod([new GssMechanismDouble()]));

		Assert.NotNull(connection);
		Assert.Equal(2, served.ServerContexts.Count);
	}

	private static byte[] OidList(params byte[][] mechanisms)
	{
		PeerDataWriter fields = new PeerDataWriter().WriteUInt32((uint)mechanisms.Length);

		foreach (byte[] oid in mechanisms)
		{
			fields.WriteString(oid);
		}

		return fields.ToArray();
	}

	private static SshMessage Request(string method, byte[] fields) => SshAuthenticationMessages.Request(
		new SshAuthenticationRequest { UserName = "alice", ServiceName = "ssh-connection", MethodName = method, MethodFields = fields });

	private async Task<SshMessage> RequestAsync(SshTransport client, string method, byte[] fields)
	{
		await client.SendAsync(Request(method, fields), Token);

		return await client.ReceiveAsync(Token);
	}

	private async Task AssertProtocolErrorAsync(SshTransport client)
	{
		SshDisconnectedException end = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await client.ReceiveAsync(Token));

		Assert.Equal(SshDisconnectReason.ProtocolError, end.Disconnect?.Reason);
	}

	/// <summary>Takes any principal of the test realm as the user of its name.</summary>
	private sealed class FirstUser : ISshGssPrincipalMapper
	{
		public ValueTask<string?> MapAsync(string principal, string requestedUserName, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<string?>(requestedUserName.Length > 0 ? requestedUserName : principal.Split('@')[0]);
	}
}
