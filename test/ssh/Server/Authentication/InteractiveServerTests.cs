// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InteractiveServerTests : IDisposable
{
	private const string USER = AuthServer.USER;
	private const string METHOD = "keyboard-interactive";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public InteractiveServerTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-AUTHKI-001")]
	public async Task OnePrompt_AnsweredRight_Succeeds()
	{
		await using ServerHost host = await StartAsync(Prompter.Code("123456"));
		await using ClientPeer peer = await ConnectAsync(host);

		SshPromptRound round = await StartConversationAsync(peer, USER);

		Assert.Equal("Code: ", Assert.Single(round.Prompts).Text);
		Replies.Success(await AnswerAsync(peer, "123456"));
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-004")]
	public async Task SeveralPrompts_AreAnsweredInOrder()
	{
		string[] received = [];
		Prompter prompter = new(async (conversation, cancellationToken) =>
		{
			IReadOnlyList<char[]> answers = await Prompter.AskAsync(conversation, cancellationToken, "First: ", "Second: ", "Third: ");
			received = [.. answers.Select(static answer => new string(answer))];

			return true;
		});
		await using ServerHost host = await StartAsync(prompter);
		await using ClientPeer peer = await ConnectAsync(host);

		SshPromptRound round = await StartConversationAsync(peer, USER);
		Replies.Success(await AnswerAsync(peer, "one", "two", "three"));

		Assert.Equal(["First: ", "Second: ", "Third: "], round.Prompts.Select(static prompt => prompt.Text));
		Assert.Equal(["one", "two", "three"], received);
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-005")]
	public async Task SeveralRounds_FollowEachOther()
	{
		Prompter prompter = new(async (conversation, cancellationToken) =>
		{
			await Prompter.AskAsync(conversation, cancellationToken, "First: ");
			await Prompter.AskAsync(conversation, cancellationToken, "Second: ");

			return true;
		});
		await using ServerHost host = await StartAsync(prompter);
		await using ClientPeer peer = await ConnectAsync(host);
		await StartConversationAsync(peer, USER);

		SshMessage second = await AnswerAsync(peer, "one");

		Assert.Equal(Replies.INFORMATION_REQUEST, second.Number);
		Assert.Equal("Second: ", Assert.Single(SshAuthenticationMessages.ParseInformationRequest(second).Prompts).Text);
		Replies.Success(await AnswerAsync(peer, "two"));
	}

	[Theory]
	[InlineData(1)]
	[InlineData(3)]
	[Trait("Case", "TC-AUTHKI-009")]
	public async Task Answers_NotAsManyAsThePrompts_Fail(int count)
	{
		Prompter prompter = new(async (conversation, cancellationToken) =>
		{
			await Prompter.AskAsync(conversation, cancellationToken, "First: ", "Second: ");

			return true;
		});
		await using ServerHost host = await StartAsync(prompter);
		await using ClientPeer peer = await ConnectAsync(host);
		await StartConversationAsync(peer, USER);

		Replies.Failure(await AnswerAsync(peer, [.. Enumerable.Repeat("answer", count)]));
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-011")]
	public async Task Answers_DeclaringFarMoreThanThePacketHolds_Disconnect()
	{
		await using ServerHost host = await StartAsync(Prompter.Code("123456"));
		await using ClientPeer peer = await ConnectAsync(host);
		await StartConversationAsync(peer, USER);
		byte[] body = new PeerDataWriter().WriteUInt32(int.MaxValue).WriteString("a").ToArray();

		await peer.Transport.SendAsync(new SshMessage(Replies.INFORMATION_RESPONSE, body), Token);

		await AssertProtocolErrorAsync(peer);
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-016")]
	public async Task UnknownUser_GetsTheUsualPromptAndFailsAfterTheDelay()
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await StartAsync(Prompter.Code("123456"), time);
		await using ClientPeer peer = await ConnectAsync(host);

		SshPromptRound round = await StartConversationAsync(peer, "mallory");

		Assert.Equal("Code: ", Assert.Single(round.Prompts).Text);
		await AssertFailsAfterTheDelayAsync(peer, time, "000000");
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-017")]
	public async Task WrongAnswer_FailsAfterTheDelayWithoutAnotherPrompt()
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await StartAsync(Prompter.Code("123456"), time);
		await using ClientPeer peer = await ConnectAsync(host);
		await StartConversationAsync(peer, USER);

		await AssertFailsAfterTheDelayAsync(peer, time, "000000");

		Replies.Failure(await peer.AuthenticateAsync(USER, "none", [], Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-017")]
	public async Task RightAnswer_OfALoginThatIsRefused_IsHeldBackLikeAWrongOne()
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await StartAsync(Prompter.Code("123456"), time, builder =>
			builder.AddAuthorizationPolicy(ServerHost.OWNER, "nobody", new DenyEverything()));
		await using ClientPeer peer = await ConnectAsync(host);
		await StartConversationAsync(peer, USER);

		await AssertFailsAfterTheDelayAsync(peer, time, "123456");
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-018")]
	public async Task Answer_WithNoPromptOutstanding_Disconnects()
	{
		await using ServerHost host = await StartAsync(Prompter.Code("123456"));
		await using ClientPeer peer = await ConnectAsync(host);

		await peer.Transport.SendAsync(SshAuthenticationMessages.InformationResponse(["123456".ToCharArray()]), Token);

		await AssertProtocolErrorAsync(peer);
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-019")]
	public async Task AnotherRequest_InsteadOfAnAnswer_AbandonsTheExchange()
	{
		using TestKey key = TestKey.Ecdsa();
		TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Prompter prompter = new(async (conversation, cancellationToken) =>
		{
			// Kept registered: the pending question may fail before the token is cancelled.
			cancellationToken.Register(() => cancelled.TrySetResult());
			await Prompter.AskAsync(conversation, cancellationToken, "Code: ");

			return true;
		});
		await using ServerHost host = await StartAsync(prompter, configure: builder => builder.WithKeys(new MemoryKeyStore().With(USER, key)));
		await using ClientPeer peer = await ConnectAsync(host);
		await StartConversationAsync(peer, USER);

		Replies.Success(await peer.PublicKeyAsync(USER, key, Token));

		await cancelled.Task.WaitAsync(Token);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-AUTHKI-020")]
	public async Task Handler_ThatThrowsOrNeverReturns_AuthenticatesNobody(bool hangs)
	{
		ManualTimeProvider time = new();
		TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Prompter prompter = new(async (_, cancellationToken) =>
		{
			if (!hangs)
			{
				throw new InvalidOperationException("handler-fault");
			}

			// Never disposed: the delay is cancelled first and, resuming here, would take this callback away before it ran.
			cancellationToken.Register(cancelled.SetResult);
			asked.SetResult();
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

			return true;
		});
		await using ServerHost host = await StartAsync(prompter, time, builder =>
			builder.UpdateServerOptions(ServerHost.OWNER, options => options.InteractiveFailureDelay = TimeSpan.Zero));
		await using ClientPeer peer = await ConnectAsync(host);
		await peer.SendRequestAsync(USER, METHOD, Requests.Interactive(), Token);

		if (!hangs)
		{
			Replies.Failure(await peer.ReceiveAsync(Token));
			Assert.Null(Assert.Single(host.Connections.List()).User);

			return;
		}

		Task<SshDisconnectedException> ended = Replies.DisconnectedAsync(peer, Token);
		// The clock is moved once the handler has the request: a connection that runs out of time before has nothing to cancel.
		await asked.Task.WaitAsync(Token);
		await Waiting.AdvanceUntilAsync(time, ended, TimeSpan.FromMinutes(1), Token);
		await cancelled.Task.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-022")]
	public async Task Answers_ReachNoLogOrAuditEvent()
	{
		using RecordingLoggerFactory log = new();
		AuditRecorder audit = new();
		await using ServerHost host = await AuthServer.StartAsync(
			Token,
			builder => builder
				.UseInteractiveAuthenticator(ServerHost.OWNER, Prompter.Code("canary-answer-5c1"))
				.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "test", audit)),
			log: log);
		await using ClientPeer peer = await ConnectAsync(host);
		await StartConversationAsync(peer, USER);

		Replies.Success(await AnswerAsync(peer, "canary-answer-5c1"));
		await Waiting.UntilAsync(() => audit.Authentications.Any(), Token);

		Assert.All(log.Entries, entry => Assert.DoesNotContain("canary-answer-5c1", entry.Everything, StringComparison.Ordinal));
		Assert.All(audit.Events, entry => Assert.DoesNotContain("canary-answer-5c1", $"{entry.Target} {entry.Action} {string.Join(' ', entry.Properties.Values)}", StringComparison.Ordinal));
	}

	private async Task<SshPromptRound> StartConversationAsync(ClientPeer peer, string user)
	{
		SshMessage request = await peer.AuthenticateAsync(user, METHOD, Requests.Interactive(), Token);
		Assert.Equal(Replies.INFORMATION_REQUEST, request.Number);

		return SshAuthenticationMessages.ParseInformationRequest(request);
	}

	private async Task<SshMessage> AnswerAsync(ClientPeer peer, params string[] answers)
	{
		await peer.Transport.SendAsync(SshAuthenticationMessages.InformationResponse([.. answers.Select(static answer => answer.ToCharArray())]), Token);

		return await peer.ReceiveAsync(Token);
	}

	// Not before the default delay of 2 seconds on the server's clock, and then at once.
	private async Task AssertFailsAfterTheDelayAsync(ClientPeer peer, ManualTimeProvider time, string answer)
	{
		Task<SshMessage> reply = AnswerAsync(peer, answer);
		await Task.Delay(200, Token);
		time.Advance(TimeSpan.FromMilliseconds(1900));
		await Task.Delay(100, Token);
		Assert.False(reply.IsCompleted);

		await Waiting.AdvanceUntilAsync(time, reply, TimeSpan.FromMilliseconds(100), Token);
		Replies.Failure(await reply);
	}

	private async Task AssertProtocolErrorAsync(ClientPeer peer)
	{
		SshDisconnectedException ended = await Replies.DisconnectedAsync(peer, Token);

		Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);
	}

	private Task<ServerHost> StartAsync(Prompter prompter, TimeProvider? time = null, Action<ISshServerBuilder>? configure = null) =>
		AuthServer.StartAsync(
			Token,
			builder =>
			{
				builder.UseInteractiveAuthenticator(ServerHost.OWNER, prompter);
				configure?.Invoke(builder);
			},
			time);

	private Task<ClientPeer> ConnectAsync(ServerHost host) => ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

	private sealed class DenyEverything : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Deny);
	}
}
