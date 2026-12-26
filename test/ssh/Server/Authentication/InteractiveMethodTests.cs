// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>The <c>keyboard-interactive</c> method of the server (RFC 4256).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InteractiveMethodTests : IDisposable
{
	private const string USER = AuthServer.USER;
	private const string METHOD = "keyboard-interactive";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ManualTimeProvider _time = new();

	public InteractiveMethodTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-AUTHKI-001")]
	[Trait("Case", "TC-AUTHKI-004")]
	public async Task Answers_ArriveInTheOrderOfThePrompts_AndAreClearedAfterwards()
	{
		ConcurrentQueue<string> received = new();
		ConcurrentQueue<char[]> buffers = new();
		Prompter prompter = new(async (conversation, cancellationToken) =>
		{
			foreach (char[] answer in await Prompter.AskAsync(conversation, cancellationToken, "First: ", "Second: ", "Third: "))
			{
				buffers.Enqueue(answer);
				received.Enqueue(new string(answer));
			}

			return conversation.UserName == USER && conversation.RemoteEndPoint is not null && conversation.Submethods == "otp";
		});
		await using AuthenticationSession session = await StartAsync(prompter);
		byte[] fields = new PeerDataWriter().WriteString(string.Empty).WriteString("otp").ToArray();

		SshPromptRound round = Round(await session.Client.AuthenticateAsync(USER, METHOD, fields, Token));
		Replies.Success(await AnswerAsync(session, "one", "two", "three"));
		await session.Login;

		Assert.Equal(["First: ", "Second: ", "Third: "], round.Prompts.Select(static prompt => prompt.Text));
		Assert.Equal(["one", "two", "three"], received);
		Assert.All(buffers, static buffer => Assert.True(buffer.AsSpan().TrimStart('\0').IsEmpty));
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-005")]
	public async Task Rounds_FollowEachOther()
	{
		Prompter prompter = new(async (conversation, cancellationToken) =>
		{
			await Prompter.AskAsync(conversation, cancellationToken, "First: ");
			await Prompter.AskAsync(conversation, cancellationToken, "Second: ");

			return true;
		});
		await using AuthenticationSession session = await StartAsync(prompter);
		await BeginAsync(session);

		SshMessage second = await AnswerAsync(session, "one");

		Assert.Equal("Second: ", Assert.Single(Round(second).Prompts).Text);
		Replies.Success(await AnswerAsync(session, "two"));
	}

	// An authenticator that carries on after the failed question does not pass the user.
	[Theory]
	[InlineData(1, false)]
	[InlineData(3, false)]
	[InlineData(1, true)]
	[Trait("Case", "TC-AUTHKI-009")]
	public async Task Answers_NotAsManyAsThePrompts_Fail(int count, bool carriesOn)
	{
		Prompter prompter = new(async (conversation, cancellationToken) =>
		{
			try
			{
				await Prompter.AskAsync(conversation, cancellationToken, "First: ", "Second: ");
			}
			catch (SshException) when (carriesOn)
			{
				return true;
			}

			return true;
		});
		await using AuthenticationSession session = await StartAsync(prompter, failureDelay: TimeSpan.Zero);
		await BeginAsync(session);

		Replies.Failure(await AnswerAsync(session, [.. Enumerable.Repeat("answer", count)]));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-AUTHKI-011")]
	public async Task Answers_DeclaringFarMoreThanThePacketHolds_Disconnect(bool carriesOn)
	{
		Prompter prompter = new(async (conversation, cancellationToken) =>
		{
			try
			{
				await Prompter.AskAsync(conversation, cancellationToken, "Code: ");
			}
			catch (SshException) when (carriesOn)
			{
				return true;
			}

			return true;
		});
		await using AuthenticationSession session = await StartAsync(prompter);
		await BeginAsync(session);
		byte[] body = new PeerDataWriter().WriteUInt32(int.MaxValue).WriteString("a").ToArray();

		await session.Client.Transport.SendAsync(new SshMessage(Replies.INFORMATION_RESPONSE, body), Token);

		SshDisconnectedException ended = await Replies.DisconnectedAsync(session.Client, Token);
		Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);
	}

	// An unknown user is asked like any other, and a failed check is held back for two seconds without another round.
	[Theory]
	[InlineData(USER)]
	[InlineData("mallory")]
	[Trait("Case", "TC-AUTHKI-016")]
	[Trait("Case", "TC-AUTHKI-017")]
	public async Task WrongAnswer_FailsOnlyAfterTheDelay(string user)
	{
		await using AuthenticationSession session = await StartAsync(Prompter.Code("123456"));
		Assert.Equal("Code: ", Assert.Single(Round(await session.Client.AuthenticateAsync(user, METHOD, Requests.Interactive(), Token)).Prompts).Text);

		Task<SshMessage> reply = AnswerAsync(session, "000000");
		await Task.Delay(100, Token);
		_time.Advance(TimeSpan.FromMilliseconds(1900));
		await Task.Delay(100, Token);
		Assert.False(reply.IsCompleted);
		await Waiting.AdvanceUntilAsync(_time, reply, TimeSpan.FromMilliseconds(100), Token);

		Replies.Failure(await reply);
	}

	// The clock does not move: neither the abandoned request nor the next one waits for the failure delay.
	[Fact]
	[Trait("Case", "TC-AUTHKI-019")]
	public async Task AnotherRequest_InsteadOfAnAnswer_CancelsTheAuthenticator_AndIsAnsweredAtOnce()
	{
		TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Prompter prompter = new(async (conversation, cancellationToken) =>
		{
			cancellationToken.Register(() => cancelled.TrySetResult());
			await Prompter.AskAsync(conversation, cancellationToken, "Code: ");

			return true;
		});
		await using AuthenticationSession session = await StartAsync(prompter);
		await BeginAsync(session);

		SshAuthenticationFailure failure = Replies.Failure(await session.Client.AuthenticateAsync(USER, "none", [], Token));

		Assert.Equal([METHOD], failure.Methods);
		await cancelled.Task.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-018")]
	public async Task Answer_WithNoPromptOutstanding_Disconnects()
	{
		await using AuthenticationSession session = await StartAsync(Prompter.Code("123456"));

		await session.Client.Transport.SendAsync(SshAuthenticationMessages.InformationResponse(["123456".ToCharArray()]), Token);

		SshDisconnectedException ended = await Replies.DisconnectedAsync(session.Client, Token);
		Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-020")]
	public async Task Authenticator_ThatThrows_Fails_AndItsConversationIsOver()
	{
		ISshInteractiveConversation? kept = null;
		Prompter prompter = new((conversation, _) =>
		{
			kept = conversation;

			throw new InvalidOperationException("handler-fault");
		});
		await using AuthenticationSession session = await StartAsync(prompter, failureDelay: TimeSpan.Zero);

		Replies.Failure(await session.Client.AuthenticateAsync(USER, METHOD, Requests.Interactive(), Token));

		await Assert.ThrowsAsync<InvalidOperationException>(() => Prompter.AskAsync(kept!, Token, "Late: ").AsTask());
	}

	[Fact]
	[Trait("Case", "TC-AUTHKI-023")]
	public async Task WithoutConfidentiality_TheMethodIsNeitherListedNorRun()
	{
		int asked = 0;
		Prompter prompter = new((_, _) => ValueTask.FromResult(Interlocked.Increment(ref asked) > 0));
		await using AuthenticationSession session = await StartAsync(
			prompter, algorithms: static ssh => ssh.ConfigureAlgorithms(UnprotectedCipher.WithoutConfidentiality));

		SshAuthenticationFailure failure = Replies.Failure(await session.Client.AuthenticateAsync(USER, METHOD, Requests.Interactive(), Token));

		Assert.Empty(failure.Methods);
		Assert.Equal(0, asked);
	}

	private static SshPromptRound Round(SshMessage message)
	{
		Assert.Equal(Replies.INFORMATION_REQUEST, message.Number);

		return SshAuthenticationMessages.ParseInformationRequest(message);
	}

	private async Task BeginAsync(AuthenticationSession session) =>
		Round(await session.Client.AuthenticateAsync(USER, METHOD, Requests.Interactive(), Token));

	private async Task<SshMessage> AnswerAsync(AuthenticationSession session, params string[] answers)
	{
		await session.Client.Transport.SendAsync(
			SshAuthenticationMessages.InformationResponse([.. answers.Select(static answer => answer.ToCharArray())]), Token);

		return await session.Client.ReceiveAsync(Token);
	}

	private Task<AuthenticationSession> StartAsync(
		ISshInteractiveAuthenticator authenticator,
		TimeSpan? failureDelay = null,
		Action<ISshBuilder>? algorithms = null) => AuthenticationSession.StartAsync(
			_ => new()
			{
				Methods = [new SshServerInteractiveMethod(authenticator, failureDelay ?? new SshServerOptions().InteractiveFailureDelay, _time)],
			},
			Token,
			algorithms);
}
