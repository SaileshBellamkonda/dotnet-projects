// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>What our client sends and accepts for the <c>keyboard-interactive</c> method (RFC 4256).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InteractiveClientTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public InteractiveClientTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-007")]
	public async Task Number60_IsReadAsARoundOfQuestions()
	{
		PromptHandlerDouble handler = new();
		byte[] key = new SignerDouble().PublicKey.Blob.ToArray();

		await AssertProtocolErrorAsync(handler, AuthenticationWire.KeyAccepted("ssh-ed25519", key));
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-016")]
	public async Task Request_CarriesNoLanguageAndNoSubmethods()
	{
		AuthenticationContextDouble context = new(AuthenticationWire.Success());
		SshKeyboardInteractiveAuthenticationMethod method = new(new PromptHandlerDouble());

		await method.AuthenticateAsync(context, Token);

		PeerDataReader reader = new(Assert.Single(context.Requests));
		Assert.Empty(reader.ReadText());
		Assert.Empty(reader.ReadText());
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-017")]
	public async Task ConfiguredSubmethods_AreSentUnchanged()
	{
		AuthenticationContextDouble context = new(AuthenticationWire.Success());
		SshKeyboardInteractiveAuthenticationMethod method = new(new PromptHandlerDouble()) { Submethods = "pam,otp" };

		await method.AuthenticateAsync(context, Token);

		PeerDataReader reader = new(Assert.Single(context.Requests));
		Assert.Empty(reader.ReadText());
		Assert.Equal("pam,otp", reader.ReadText());
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-018")]
	public async Task RoundWithoutQuestions_IsShown_AndAnsweredWithNone()
	{
		PromptHandlerDouble handler = new();

		AuthenticationContextDouble context = await RunRoundAsync(handler, AuthenticationWire.Questions("Notice", "Your account was checked."));

		SshPromptRound round = Assert.Single(handler.Requests).Round;
		Assert.Equal("Notice", round.Name);
		Assert.Equal("Your account was checked.", round.Instruction);
		SshMessage response = Assert.Single(context.Sent);
		Assert.Equal(AuthenticationWire.METHOD_61, response.Number);
		Assert.Empty(AuthenticationWire.Answers(response));
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-019")]
	public async Task EmptyNameAndInstruction_AreAccepted()
	{
		PromptHandlerDouble handler = new();

		AuthenticationContextDouble context = await RunRoundAsync(handler, AuthenticationWire.Questions(string.Empty, string.Empty, ("Code: ", 0)));

		SshPromptRound round = Assert.Single(handler.Requests).Round;
		Assert.Empty(round.Name);
		Assert.Empty(round.Instruction);
		Assert.Equal("Code: ", Assert.Single(round.Prompts).Text);
		Assert.Equal(["123456"], AuthenticationWire.Answers(Assert.Single(context.Sent)));
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-020")]
	public async Task EmptyQuestion_EndsTheConnection()
	{
		PromptHandlerDouble handler = new();

		await AssertProtocolErrorAsync(handler, AuthenticationWire.Questions("Verify", string.Empty, (string.Empty, 0)));
	}

	[Theory]
	[InlineData(uint.MaxValue)]
	[InlineData(17U)]
	[Trait("Case", "TC-AUTHCLIENT-021")]
	public async Task TooManyQuestions_EndTheConnection(uint count)
	{
		PromptHandlerDouble handler = new();
		PeerDataWriter body = AuthenticationWire.Header("Verify", string.Empty, count);

		for (uint index = 0; index < count && index < 17; index++)
		{
			body.WriteString("Code: ").WriteBoolean(false);
		}

		await AssertProtocolErrorAsync(handler, AuthenticationWire.Method(AuthenticationWire.METHOD_60, body), maximumPrompts: 16);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-022")]
	public async Task LinesOfAnInstruction_AreKept()
	{
		PromptHandlerDouble handler = new();

		await RunRoundAsync(handler, AuthenticationWire.Questions("Verify", "first line\r\nsecond line", ("Code: ", 0)));

		string[] lines = Assert.Single(handler.Requests).Round.Instruction.ReplaceLineEndings("\n").Split('\n');
		Assert.Equal(["first line", "second line"], lines);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-023")]
	public async Task EmptyAnswer_IsSent()
	{
		AuthenticationContextDouble context = await RunRoundAsync(new PromptHandlerDouble(string.Empty), AuthenticationWire.Questions("Verify", string.Empty, ("Code: ", 0)));

		Assert.Equal([string.Empty], AuthenticationWire.Answers(Assert.Single(context.Sent)));
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-024")]
	public async Task EchoFlags_ReachTheHandler()
	{
		PromptHandlerDouble handler = new();

		await RunRoundAsync(handler, AuthenticationWire.Questions("Verify", string.Empty, ("User: ", 1), ("Code: ", 0), ("Token: ", 2)));

		Assert.Equal([true, false, true], Assert.Single(handler.Requests).Round.Prompts.Select(static prompt => prompt.Echo));
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-025")]
	public async Task LongTexts_ReachTheHandler_Escaped()
	{
		PromptHandlerDouble handler = new();
		string text = "\u001b[31m" + new string('a', 500) + "\u0007";

		await RunRoundAsync(handler, AuthenticationWire.Questions(text, string.Empty, (text, 0)));

		SshPromptRound round = Assert.Single(handler.Requests).Round;

		foreach (string shown in new[] { round.Name, Assert.Single(round.Prompts).Text })
		{
			Assert.Contains(new string('a', 30), shown, StringComparison.Ordinal);
			Assert.DoesNotContain('\u001b', shown);
			Assert.DoesNotContain('\u0007', shown);
		}
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-027")]
	public async Task ServerThatKeepsAsking_IsGivenUpOn_AfterTenRounds()
	{
		PromptHandlerDouble handler = new();
		AuthenticationContextDouble context = new() { Afterwards = AuthenticationWire.Questions("Verify", string.Empty, ("Code: ", 0)) };
		context.Options.MaximumPromptRounds = 10;
		SshKeyboardInteractiveAuthenticationMethod method = new(handler);

		SshException? failure = await context.RunAsync(method, Token);

		Assert.IsType<SshAuthenticationException>(failure);
		Assert.Equal(10, context.Sent.Count);
		Assert.Equal(10, handler.Requests.Count);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-028")]
	public async Task UnexpectedNumber_EndsTheConnection()
	{
		PromptHandlerDouble handler = new();

		await AssertProtocolErrorAsync(handler, AuthenticationWire.Method(AuthenticationWire.METHOD_61, new PeerDataWriter().WriteUInt32(0)));
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-029")]
	[Trait("Category", "Pending")]
	public async Task SecondRoundBeforeTheAnswer_EndsTheConnection()
	{
		PromptHandlerDouble handler = new() { BeforeAnswer = static token => Task.Delay(Timeout.Infinite, token) };
		await using TestServer server = new();
		await using TestClient client = new(server.Connector);
		SshPromptRound round = new() { Prompts = [new SshPrompt("Code: ", Echo: false)] };
		Task<SshConnection> serving = server.AcceptAsync(
			request => request is { MethodName: "keyboard-interactive" }
				? [SshAuthenticationMessages.InformationRequest(round), SshAuthenticationMessages.InformationRequest(round)]
				: [SshAuthenticationMessages.Failure(["keyboard-interactive"], partialSuccess: false)],
			Token);
		SshConnectionIdentity identity = TestClient.Identity(server, new SshKeyboardInteractiveAuthenticationMethod(handler));

		SshException failure = await Assert.ThrowsAnyAsync<SshException>(() => client.ConnectAsync(identity, Token));

		Assert.Equal(SshDisconnectReason.ProtocolError, failure.DisconnectReason);
		Assert.False(serving.IsCompletedSuccessfully);
	}

	// The answers are often passwords, so the method asks for them as the password method does.
	[Theory]
	[InlineData(SshTransportProtections.Confidentiality | SshTransportProtections.Integrity)]
	[InlineData(SshTransportProtections.Integrity | SshTransportProtections.ServerAuthentication)]
	[Trait("Case", "TC-AUTHKI-023")]
	public async Task TransportThatProtectsTooLittle_IsSentNoRequest(SshTransportProtections protection)
	{
		PromptHandlerDouble handler = new();
		AuthenticationContextDouble context = new(AuthenticationWire.Success()) { Protection = protection };
		SshKeyboardInteractiveAuthenticationMethod method = new(handler);

		await Assert.ThrowsAsync<SshAuthenticationException>(() => method.AuthenticateAsync(context, Token).AsTask());

		Assert.Empty(context.Requests);
		Assert.Empty(handler.Requests);
	}

	// The arrays of the handler pass to the method, which overwrites them.
	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-023")]
	public async Task Answers_AreClearedOnceSent()
	{
		char[] answer = "123456".ToCharArray();
		AuthenticationContextDouble context = new(AuthenticationWire.Questions("Verify", string.Empty, ("Code: ", 0)), AuthenticationWire.Success());
		SshKeyboardInteractiveAuthenticationMethod method = new(new FixedAnswers([answer]));

		await method.AuthenticateAsync(context, Token);

		Assert.Equal(["123456"], AuthenticationWire.Answers(Assert.Single(context.Sent)));
		Assert.True(answer.AsSpan().TrimStart('\0').IsEmpty);
	}

	// A handler that returns nothing gives the method up; one that returns too few answers is not passed on.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-AUTHCLIENT-021")]
	public async Task HandlerThatDoesNotAnswerEveryQuestion_SendsNoResponse(bool givesUp)
	{
		char[] only = "123456".ToCharArray();
		AuthenticationContextDouble context = new(AuthenticationWire.Questions("Verify", string.Empty, ("First: ", 0), ("Second: ", 0)));
		SshKeyboardInteractiveAuthenticationMethod method = new(new FixedAnswers(givesUp ? null : [only]));

		SshException? failure = await context.RunAsync(method, Token);

		Assert.Equal(!givesUp, failure is SshAuthenticationException);
		Assert.Empty(context.Sent);
		Assert.Equal(!givesUp, only.AsSpan().TrimStart('\0').IsEmpty);
	}

	public void Dispose() => _timeout.Dispose();

	private async Task<AuthenticationContextDouble> RunRoundAsync(PromptHandlerDouble handler, SshAuthenticationReply round)
	{
		AuthenticationContextDouble context = new(round, AuthenticationWire.Success());
		SshKeyboardInteractiveAuthenticationMethod method = new(handler);

		await method.AuthenticateAsync(context, Token);

		return context;
	}

	private async Task AssertProtocolErrorAsync(PromptHandlerDouble handler, SshAuthenticationReply reply, int maximumPrompts = 32)
	{
		AuthenticationContextDouble context = new(reply);
		context.Options.MaximumPrompts = maximumPrompts;
		SshKeyboardInteractiveAuthenticationMethod method = new(handler);

		SshException failure = await Assert.ThrowsAnyAsync<SshException>(() => method.AuthenticateAsync(context, Token).AsTask());

		Assert.Equal(SshDisconnectReason.ProtocolError, failure.DisconnectReason);
		Assert.Empty(handler.Requests);
		Assert.Empty(context.Sent);
	}

	private sealed class FixedAnswers(IReadOnlyList<char[]>? answers) : ISshPromptHandler
	{
		public ValueTask<IReadOnlyList<char[]>?> AnswerAsync(SshPromptRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(answers);
	}
}
