// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Authentication.Gssapi.Doubles;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>The <c>gssapi-with-mic</c> method of a server (RFC 4462 section 3).</summary>
public sealed partial class GssapiTests
{
	[Fact]
	[Trait("Case", "TC-GSSAPI-003")]
	public async Task Server_TakesTheFirstMechanismItSupports()
	{
		SshGssapiWithMicServerMethod method = Server(new GssScript());

		(_, IReadOnlyList<SshMessage> sent) = await ServeAsync(
			method,
			Request(method, Oids.Unknown, Oids.KerberosV5),
			(GssNumbers.ERRTOK, Data("stop"u8)));

		Assert.Equal(GssNumbers.RESPONSE, sent[0].Number);
		Assert.Equal(Oids.KerberosV5, ReadString(sent[0]));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-004")]
	public async Task Server_WithNoSupportedMechanism_FailsWithoutAContext()
	{
		GssMechanismDouble mechanism = new();
		SshGssapiWithMicServerMethod method = new([mechanism], new MapperDouble());

		(SshServerAuthenticationResult result, IReadOnlyList<SshMessage> sent) = await ServeAsync(method, Request(method, Oids.Unknown));

		Assert.Equal(SshServerAuthenticationDecision.Rejected, result.Decision);
		Assert.Empty(sent);
		Assert.Empty(mechanism.ServerContexts);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-006")]
	public async Task Spnego_IsNeverSelected()
	{
		GssMechanismDouble spnego = new(oid: Oids.Spnego);
		SshGssapiWithMicServerMethod method = new([spnego, new GssMechanismDouble()], new MapperDouble());

		(_, IReadOnlyList<SshMessage> sent) = await ServeAsync(
			method,
			Request(method, Oids.Spnego, Oids.KerberosV5),
			(GssNumbers.ERRTOK, Data("stop"u8)));
		(SshServerAuthenticationResult alone, IReadOnlyList<SshMessage> none) = await ServeAsync(method, Request(method, Oids.Spnego));

		Assert.Equal(Oids.KerberosV5, ReadString(sent[0]));
		Assert.Equal(SshServerAuthenticationDecision.Rejected, alone.Decision);
		Assert.Empty(none);
		Assert.Empty(spnego.ServerContexts);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-018")]
	public Task Server_ThatRequiresIntegrity_RefusesAContextWithoutIt() =>
		AssertEndRefusedAsync(new GssScript { Integrity = false }, (GssNumbers.EXCHANGE_COMPLETE, null));

	[Fact]
	[Trait("Case", "TC-GSSAPI-019")]
	public Task CompletionMessage_WhenThereIsIntegrity_Fails() =>
		AssertEndRefusedAsync(new GssScript(), (GssNumbers.EXCHANGE_COMPLETE, null));

	[Fact]
	[Trait("Case", "TC-GSSAPI-020")]
	public async Task Mic_WhenThereIsNoIntegrity_Fails()
	{
		SshGssapiWithMicServerMethod method = new(
			[new GssMechanismDouble(new GssScript { Integrity = false })],
			new MapperDouble(),
			new SshGssapiServerOptions { RequireIntegrity = false });

		(SshServerAuthenticationResult result, _) = await ServeAsync(
			method,
			Request(method, Oids.KerberosV5),
			(GssNumbers.TOKEN, Data("c1"u8)),
			(GssNumbers.TOKEN, Data("c2"u8)),
			Mic(MethodContext.CoveredBytes("gssapi-with-mic")));

		Assert.Equal(SshServerAuthenticationDecision.Rejected, result.Decision);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-021")]
	public async Task Mic_BeforeTheContextIsComplete_Fails()
	{
		SshGssapiWithMicServerMethod method = Server(new GssScript());

		(SshServerAuthenticationResult result, _) = await ServeAsync(
			method,
			Request(method, Oids.KerberosV5),
			(GssNumbers.TOKEN, Data("c1"u8)),
			Mic(MethodContext.CoveredBytes("gssapi-with-mic")));

		Assert.Equal(SshServerAuthenticationDecision.Rejected, result.Decision);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-022")]
	public async Task WrongMic_Fails()
	{
		byte[] changed = GssContextDouble.Code(MethodContext.CoveredBytes("gssapi-with-mic"));
		changed[0] ^= 1;
		byte[] otherSession = new byte[32];

		await AssertEndRefusedAsync(new GssScript(), (GssNumbers.MIC, Data(changed)));
		await AssertEndRefusedAsync(new GssScript(), Mic(MethodContext.CoveredBytes("gssapi-with-mic", session: otherSession)));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-023")]
	public async Task NewRequest_StartsANewContext()
	{
		GssMechanismDouble mechanism = new();
		SshGssapiWithMicServerMethod method = new([mechanism], new MapperDouble());
		using CancellationTokenSource abandoned = CancellationTokenSource.CreateLinkedTokenSource(Token);
		ServerContext first = Request(method, Oids.KerberosV5);
		first.Push(GssNumbers.TOKEN, Data("c1"u8));
		Task<SshServerAuthenticationResult> half = method.AuthenticateAsync(first, abandoned.Token).AsTask();
		Assert.Equal(GssNumbers.RESPONSE, (await first.NextAsync(half, Token)).Number);
		Assert.Equal(GssNumbers.TOKEN, (await first.NextAsync(half, Token)).Number);
		// The libraries abandon the running request when a new one arrives.
		await abandoned.CancelAsync();
		await Ending.OfAsync(half);
		Assert.True(half.IsCanceled);

		(SshServerAuthenticationResult result, _) = await ServeAsync(method, Request(method, Oids.KerberosV5), (GssNumbers.TOKEN, Data("c2"u8)));

		Assert.Equal(SshServerAuthenticationDecision.Rejected, result.Decision);
		Assert.Equal(2, mechanism.ServerContexts.Count);
		Assert.All(mechanism.ServerContexts, static context => Assert.True(context.IsDisposed));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-024")]
	public async Task EmptyUserName_IsTheUserOfThePrincipal()
	{
		Linked linked = await MethodLink.RunAsync(
			new SshGssapiWithMicClientMethod([new GssMechanismDouble()]),
			Server(new GssScript()),
			Token,
			user: string.Empty);

		Assert.Equal(SshServerAuthenticationDecision.Accepted, linked.Result.Decision);
		Assert.Equal("alice", linked.Result.UserName);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-025")]
	public Task PrincipalWithNoMapping_Fails() => AssertEndRefusedAsync(
		new GssScript { Principal = "mallory@EXAMPLE.COM" },
		Mic(MethodContext.CoveredBytes("gssapi-with-mic")));

	[Fact]
	[Trait("Case", "TC-GSSAPI-026")]
	public async Task Principal_OfAnotherUser_Fails()
	{
		Linked linked = await MethodLink.RunAsync(
			new SshGssapiWithMicClientMethod([new GssMechanismDouble()]),
			Server(new GssScript()),
			Token,
			user: "root");

		Assert.Equal(SshServerAuthenticationDecision.Rejected, linked.Result.Decision);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-027")]
	public async Task ServerFailure_SendsTheErrorThenTheErrorToken()
	{
		SshGssError error = new() { MajorStatus = 1, MinorStatus = 2, Message = "The ticket has expired." };
		SshGssapiWithMicServerMethod method = Server(new GssScript { ServerError = error });

		(SshServerAuthenticationResult result, IReadOnlyList<SshMessage> sent) = await ServeAsync(
			method,
			Request(method, Oids.KerberosV5),
			(GssNumbers.TOKEN, Data("c1"u8)));

		Assert.Equal(SshServerAuthenticationDecision.Rejected, result.Decision);
		Assert.Equal([GssNumbers.RESPONSE, GssNumbers.ERROR, GssNumbers.ERRTOK], sent.Select(static message => message.Number));
		PeerDataReader reader = new(sent[1].Body);
		Assert.Equal(1U, reader.ReadUInt32());
		Assert.Equal(2U, reader.ReadUInt32());
		Assert.Equal("The ticket has expired.", reader.ReadText());
		Assert.Equal(GssContextDouble.ErrorToken, ReadString(sent[2]));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-028")]
	public async Task ClientErrorToken_IsSent_AndNoFailureAnswersIt()
	{
		// An error token answers a token of the server, so the context fails at its second step.
		GssScript script = new() { ClientError = new SshGssError { Message = "The reply is not for this ticket." }, ClientTokensBeforeError = 1 };
		SshGssapiWithMicClientMethod client = new([new GssMechanismDouble(script)]);
		ClientContext context = new(client.Messages);
		Task run = client.AuthenticateAsync(context, Token).AsTask();
		await context.NextAsync(run, Token);
		context.Reply(GssNumbers.RESPONSE, Data(Oids.KerberosV5));
		Assert.Equal(GssNumbers.TOKEN, (await context.NextAsync(run, Token)).Number);
		context.Reply(GssNumbers.TOKEN, Data("s1"u8));
		SshMessage error = await context.NextAsync(run, Token);
		Assert.Equal(GssNumbers.ERRTOK, error.Number);
		SshException failure = await Assert.ThrowsAsync<SshException>(() => run);
		// No reply comes for this request, so the method gives it up and the next method can run.
		Assert.True(context.Abandoned);
		Assert.Null(failure.DisconnectReason);
		SshGssapiWithMicServerMethod server = Server(new GssScript());

		(SshServerAuthenticationResult result, IReadOnlyList<SshMessage> sent) = await ServeAsync(
			server,
			Request(server, Oids.KerberosV5),
			(GssNumbers.ERRTOK, Data(ReadString(error))));

		// Answered: the libraries send nothing and count no failure.
		Assert.Equal(SshServerAuthenticationDecision.Answered, result.Decision);
		Assert.Equal(GssNumbers.RESPONSE, Assert.Single(sent).Number);
	}

	[Theory]
	[InlineData(10, SshServerAuthenticationDecision.Accepted)]
	[InlineData(11, SshServerAuthenticationDecision.Rejected)]
	[Trait("Case", "TC-GSSAPI-030")]
	public async Task TokenRounds_AreBounded(int tokens, SshServerAuthenticationDecision expected)
	{
		SshGssapiWithMicServerMethod method = Server(new GssScript { Rounds = tokens });
		List<(byte, PeerDataWriter?)> messages =
		[
			.. Enumerable.Range(1, tokens).Select(static round => (GssNumbers.TOKEN, (PeerDataWriter?)new PeerDataWriter().WriteString($"c{round}"))),
			Mic(MethodContext.CoveredBytes("gssapi-with-mic")),
		];

		(SshServerAuthenticationResult result, _) = await ServeAsync(method, Request(method, Oids.KerberosV5), [.. messages]);

		Assert.Equal(expected, result.Decision);
	}

	private static SshGssapiWithMicServerMethod Server(GssScript script) => new([new GssMechanismDouble(script)], new MapperDouble());

	private static PeerDataWriter Data(ReadOnlySpan<byte> value) => new PeerDataWriter().WriteString(value);

	private static (byte Number, PeerDataWriter? Body) Mic(byte[] covered) => (GssNumbers.MIC, Data(GssContextDouble.Code(covered)));

	/// <summary>Makes the context of a request that lists the mechanisms.</summary>
	private static ServerContext Request(SshGssapiWithMicServerMethod method, params byte[][] mechanisms)
	{
		PeerDataWriter fields = new PeerDataWriter().WriteUInt32((uint)mechanisms.Length);

		foreach (byte[] oid in mechanisms)
		{
			fields.WriteString(oid);
		}

		return new ServerContext(method.Messages) { RequestFields = fields.ToArray() };
	}

	/// <summary>Handles the request with the client's messages waiting for it.</summary>
	private async Task<(SshServerAuthenticationResult Result, IReadOnlyList<SshMessage> Sent)> ServeAsync(
		ISshServerAuthenticationMethod method,
		ServerContext context,
		params (byte Number, PeerDataWriter? Body)[] messages)
	{
		foreach ((byte number, PeerDataWriter? body) in messages)
		{
			context.Push(number, body);
		}

		SshServerAuthenticationResult result = await method.AuthenticateAsync(context, Token);

		return (result, [.. context.Sent]);
	}

	/// <summary>Completes a context of two tokens and checks that the message that ends the exchange is refused.</summary>
	private async Task AssertEndRefusedAsync(GssScript script, (byte Number, PeerDataWriter? Body) end)
	{
		SshGssapiWithMicServerMethod method = Server(script);

		(SshServerAuthenticationResult result, _) = await ServeAsync(
			method,
			Request(method, Oids.KerberosV5),
			(GssNumbers.TOKEN, Data("c1"u8)),
			(GssNumbers.TOKEN, Data("c2"u8)),
			end);

		Assert.Equal(SshServerAuthenticationDecision.Rejected, result.Decision);
	}
}
