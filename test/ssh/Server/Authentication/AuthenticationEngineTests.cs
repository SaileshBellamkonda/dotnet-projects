// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// The rules of <c>ssh-userauth</c> that hold for every method (RFC 4252 sections 4 to 6), on the server's
/// authentication alone. The methods are doubles, so that nothing here depends on a credential.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthenticationEngineTests : IDisposable
{
	private const string USER = AuthServer.USER;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuthenticationEngineTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-AUTHPK-001")]
	public async Task Service_StartsWithTheBanner_AndSuccessSaysWhoLoggedInAndHow()
	{
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Word()], Options = new SshServerOptions { Banner = "Keep out." } });

		SshMessage banner = await session.Client.Transport.ReceiveAsync(Token);
		Assert.Equal("Keep out.", SshAuthenticationMessages.ParseBanner(banner).Message);
		Replies.Success(await SendWordAsync(session, "yes"));

		SshAuthenticatedUser user = await session.Login;
		Assert.Equal(USER, user.UserName);
		Assert.Equal(["word"], user.Methods);
		Assert.Equal(AuthenticationSession.Source, user.RemoteEndPoint);
		Assert.Empty(user.KeyFingerprints);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-023")]
	public async Task NoneRequest_ListsTheMethodsWithoutNone()
	{
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Word(), Method.Word("other")] });

		SshAuthenticationFailure failure = Replies.Failure(await session.Client.AuthenticateAsync(USER, "none", [], Token));

		Assert.Equal(["word", "other"], failure.Methods);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-024")]
	public async Task NoneRequest_IsAcceptedOnlyWhereThePolicySaysSo()
	{
		Requirements policy = new(static user => user == "guest"
			? new SshAuthenticationRequirement { AllowsNone = true }
			: new SshAuthenticationRequirement { Sequences = [["word"]] });
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Word()], Policy = policy });

		Replies.Failure(await session.Client.AuthenticateAsync(USER, "none", [], Token));
		Replies.Success(await session.Client.AuthenticateAsync("guest", "none", [], Token));

		Assert.Empty((await session.Login).Methods);
	}

	// A requirement that sets nothing, or an empty sequence, is passed by nothing.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-001")]
	public async Task RequirementWithoutAMethod_AdmitsNobody()
	{
		Requirements policy = new(static _ => new SshAuthenticationRequirement { Sequences = [[]] });
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Word()], Policy = policy });

		SshAuthenticationFailure none = Replies.Failure(await session.Client.AuthenticateAsync(USER, "none", [], Token));
		SshAuthenticationFailure word = Replies.Failure(await SendWordAsync(session, "yes"));

		Assert.Empty(none.Methods);
		Assert.Empty(word.Methods);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-025")]
	public async Task UnrecognisedMethod_FailsAndCounts()
	{
		await using AuthenticationSession session = await StartAsync(new()
		{
			Methods = [Method.Word()],
			Limits = new SshLimits { MaximumAuthenticationAttempts = 2 },
		});

		int answered = await Replies.UntilDisconnectedAsync(
			3, _ => session.Client.AuthenticateAsync(USER, "made-up@example.com", [], Token), SshMessageNumbers.USERAUTH_FAILURE);

		Assert.Equal(2, answered);
		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(() => session.Login);
		Assert.Equal(SshDisconnectReason.NoMoreAuthMethodsAvailable, ended.DisconnectReason);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-031")]
	public async Task UnknownService_Fails()
	{
		Method word = Method.Word();
		await using AuthenticationSession session = await StartAsync(new() { Methods = [word] });

		await session.Client.SendRequestAsync(USER, "word", Text("yes"), Token, "no-such-service");

		Replies.Failure(await session.Client.ReceiveAsync(Token));
		Assert.Equal(0, word.Runs);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-045")]
	public async Task UserNameThatIsNotUtf8_FailsWithoutRunningAMethod()
	{
		Method word = Method.Word();
		await using AuthenticationSession session = await StartAsync(new() { Methods = [word] });
		byte[] body = new PeerDataWriter().WriteString([0x61, 0xff]).WriteString(Requests.SERVICE).WriteString("word").WriteString("yes").ToArray();

		await session.Client.Transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_REQUEST, body), Token);

		Replies.Failure(await session.Client.ReceiveAsync(Token));
		Assert.Equal(0, word.Runs);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-044")]
	public async Task TruncatedRequest_Disconnects()
	{
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Word()] });

		await session.Client.Transport.SendAsync(
			new SshMessage(SshMessageNumbers.USERAUTH_REQUEST, new PeerDataWriter().WriteString(USER).ToArray()), Token);

		await AssertDisconnectedAsync(session, SshDisconnectReason.ProtocolError);
	}

	// Numbers from 80 are for after authentication (RFC 4252 section 6); 60 to 79 need a method that is running.
	[Theory]
	[InlineData(SshMessageNumbers.GLOBAL_REQUEST)]
	[InlineData(SshMessageNumbers.CHANNEL_OPEN)]
	[InlineData(SshMessageNumbers.AUTHENTICATION_METHOD_FIRST)]
	[InlineData(SshMessageNumbers.USERAUTH_SUCCESS)]
	[Trait("Case", "TC-AUTHPK-038")]
	public async Task MessageThatDoesNotBelongBeforeSuccess_Disconnects(byte number)
	{
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Word()] });

		await session.Client.Transport.SendAsync(new SshMessage(number, new byte[8]), Token);

		await AssertDisconnectedAsync(session, SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-026")]
	public async Task SilentClient_IsDisconnectedAtTheAuthenticationTimeout()
	{
		ManualTimeProvider time = new();
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Word()], TimeProvider = time });
		Task<SshDisconnectedException> ended = Replies.DisconnectedAsync(session.Client, Token);

		time.Advance(TimeSpan.FromMinutes(1));
		await Task.Delay(100, Token);
		Assert.False(ended.IsCompleted);
		await Waiting.AdvanceUntilAsync(time, ended, TimeSpan.FromSeconds(61), Token);

		Assert.Equal(SshDisconnectReason.ByApplication, (await ended).Disconnect?.Reason);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => session.Login);
	}

	// Also a method that does not watch its token cannot keep the connection open.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-SRVAUTH-004")]
	public async Task MethodThatNeverReturns_IsLeftAtTheAuthenticationTimeout(bool watchesItsToken)
	{
		ManualTimeProvider time = new();
		Method hanging = Method.Hanging(watchesItsToken);
		await using AuthenticationSession session = await StartAsync(new() { Methods = [hanging], TimeProvider = time });
		await session.Client.SendRequestAsync(USER, "word", [], Token);
		await hanging.Started.WaitAsync(Token);

		Task<SshDisconnectedException> ended = Replies.DisconnectedAsync(session.Client, Token);
		await Waiting.AdvanceUntilAsync(time, ended, TimeSpan.FromMinutes(1), Token);

		Assert.Equal(SshDisconnectReason.ByApplication, (await ended).Disconnect?.Reason);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => session.Login.WaitAsync(Token));
		Assert.Equal(watchesItsToken, hanging.Cancelled.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-005")]
	public async Task ClientThatLeaves_CancelsTheMethod()
	{
		Method hanging = Method.Hanging(watchesItsToken: true);
		await using AuthenticationSession session = await StartAsync(new() { Methods = [hanging] });
		await session.Client.SendRequestAsync(USER, "word", [], Token);
		await hanging.Started.WaitAsync(Token);

		await session.Client.Transport.DisconnectAsync(cancellationToken: Token);

		await hanging.Cancelled.WaitAsync(Token);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => session.Login.WaitAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-003")]
	public async Task MethodThatThrows_FailsWithoutTellingWhy()
	{
		Method throwing = new("word", static (_, _) => throw new InvalidOperationException("secret-detail-marker"));
		await using AuthenticationSession session = await StartAsync(new() { Methods = [throwing] });

		SshMessage answer = await SendWordAsync(session, "yes");

		Replies.Failure(answer);
		Assert.DoesNotContain("secret-detail-marker", System.Text.Encoding.UTF8.GetString(answer.Body.Span), StringComparison.Ordinal);
		Replies.Failure(await session.Client.AuthenticateAsync(USER, "none", [], Token));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-033")]
	public async Task DisconnectReasonOfAMethod_IsHonoured()
	{
		Method strict = new("word", static (_, _) =>
			throw new SshException("Not well formed.") { DisconnectReason = SshDisconnectReason.ProtocolError });
		await using AuthenticationSession session = await StartAsync(new() { Methods = [strict] });

		await session.Client.SendRequestAsync(USER, "word", [], Token);

		await AssertDisconnectedAsync(session, SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-034")]
	public async Task PipelinedRequests_AreAnsweredInOrder()
	{
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Word()] });

		foreach (string word in (string[])["no", "never", "yes"])
		{
			await session.Client.SendRequestAsync(USER, "word", Text(word), Token);
		}

		Replies.Failure(await session.Client.ReceiveAsync(Token));
		Replies.Failure(await session.Client.ReceiveAsync(Token));
		Replies.Success(await session.Client.ReceiveAsync(Token));
	}

	// What the client sends behind a request that succeeds is left on the transport for the service that starts.
	[Fact]
	[Trait("Case", "TC-AUTHPK-037")]
	public async Task MessageSentWithTheLastRequest_IsLeftForTheService()
	{
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Word()] });

		await session.Client.SendRequestAsync(USER, "word", Text("yes"), Token);
		await session.Client.Transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, new byte[] { 0, 0, 0, 1, 0x78, 0 }), Token);

		await session.Login;
		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await session.Server.ReceiveAsync(Token)).Number);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-033")]
	public async Task Method_ExchangesItsDeclaredMessages()
	{
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Question()] });

		Assert.Equal(60, (await session.Client.AuthenticateAsync(USER, "word", [], Token)).Number);
		await session.Client.Transport.SendAsync(new SshMessage(61, Text("yes")), Token);

		Replies.Success(await session.Client.ReceiveAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-033")]
	public async Task NewRequest_WhileAMethodWaits_IsTheOnlyOneAnswered()
	{
		Method question = Method.Question();
		await using AuthenticationSession session = await StartAsync(new() { Methods = [question, Method.Word("other")] });
		Assert.Equal(60, (await session.Client.AuthenticateAsync(USER, "word", [], Token)).Number);

		Replies.Success(await session.Client.AuthenticateAsync(USER, "other", Text("yes"), Token));

		Assert.Equal(["other"], (await session.Login).Methods);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-033")]
	public async Task AbandonedRequests_CountTowardTheAttempts()
	{
		await using AuthenticationSession session = await StartAsync(new()
		{
			Methods = [Method.Question()],
			Limits = new SshLimits { MaximumAuthenticationAttempts = 2 },
		});

		int answered = await Replies.UntilDisconnectedAsync(3, _ => session.Client.AuthenticateAsync(USER, "word", [], Token), 60);

		Assert.Equal(2, answered);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-033")]
	public async Task AbandonedRequest_IsToldToTheGuardAsRejected()
	{
		Guard guard = new(allowed: int.MaxValue);
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Question(), Method.Word("other")], Guard = guard });
		Assert.Equal(60, (await session.Client.AuthenticateAsync(USER, "word", [], Token)).Number);

		Replies.Success(await session.Client.AuthenticateAsync(USER, "other", Text("yes"), Token));

		await session.Login;
		Assert.Equal([SshServerAuthenticationDecision.Rejected, SshServerAuthenticationDecision.Accepted], guard.Outcomes);
	}

	// Once a method has passed, "none" is no way to skip the rest of the sequence.
	[Fact]
	[Trait("Case", "TC-AUTHPK-024")]
	public async Task NoneAfterAPartialSuccess_IsRefused()
	{
		Requirements policy = new(static _ => new SshAuthenticationRequirement { AllowsNone = true, Sequences = [["word", "other"]] });
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Word(), Method.Word("other")], Policy = policy });
		Replies.Failure(await SendWordAsync(session, "yes"), partialSuccess: true);

		SshAuthenticationFailure failure = Replies.Failure(await session.Client.AuthenticateAsync(USER, "none", [], Token));

		Assert.Equal(["other"], failure.Methods);
		Replies.Success(await session.Client.AuthenticateAsync(USER, "other", Text("yes"), Token));
		Assert.Equal(["word", "other"], (await session.Login).Methods);
	}

	// A number the method did not declare for the client, or one more than it declared.
	[Theory]
	[InlineData(62)]
	[InlineData(60)]
	[Trait("Case", "TC-AUTHPK-038")]
	public async Task UndeclaredMethodMessage_Disconnects(byte number)
	{
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Question()] });
		Assert.Equal(60, (await session.Client.AuthenticateAsync(USER, "word", [], Token)).Number);

		await session.Client.Transport.SendAsync(new SshMessage(number, Text("yes")), Token);

		await AssertDisconnectedAsync(session, SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-027")]
	public async Task FailedAttempts_AtTheLimit_AreAnsweredAndThenDisconnect()
	{
		Method word = Method.Word();
		await using AuthenticationSession session = await StartAsync(new() { Methods = [word], Limits = new SshLimits { MaximumAuthenticationAttempts = 3 } });

		int answered = await Replies.UntilDisconnectedAsync(4, _ => SendWordAsync(session, "no"), SshMessageNumbers.USERAUTH_FAILURE);

		Assert.Equal(3, answered);
		Assert.Equal(3, word.Runs);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-001")]
	public async Task FailedAttempts_ByDefault_DisconnectAtTheTwentieth()
	{
		await using AuthenticationSession session = await StartAsync(new() { Methods = [Method.Word()] });

		int answered = await Replies.UntilDisconnectedAsync(21, _ => SendWordAsync(session, "no"), SshMessageNumbers.USERAUTH_FAILURE);

		Assert.Equal(20, answered);
		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(() => session.Login);
		Assert.Equal(SshDisconnectReason.NoMoreAuthMethodsAvailable, ended.DisconnectReason);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-046")]
	public async Task SequenceOfTwoMethods_IsPartialAfterTheFirst_AndSucceedsOnce()
	{
		await using AuthenticationSession session = await StartAsync(new()
		{
			Methods = [Method.Word(), Method.Word("other")],
			Policy = Requirements.Sequence("word", "other"),
		});

		SshAuthenticationFailure early = Replies.Failure(await session.Client.AuthenticateAsync(USER, "other", Text("yes"), Token));
		Assert.Equal(["word"], early.Methods);
		SshAuthenticationFailure partial = Replies.Failure(await SendWordAsync(session, "yes"), partialSuccess: true);
		Assert.Equal(["other"], partial.Methods);
		Replies.Success(await session.Client.AuthenticateAsync(USER, "other", Text("yes"), Token));

		Assert.Equal(["word", "other"], (await session.Login).Methods);
	}

	[Theory]
	[InlineData("bob", Requests.SERVICE)]
	[InlineData(USER, "no-such-service")]
	[Trait("Case", "TC-AUTHPK-029")]
	[Trait("Case", "TC-AUTHPK-030")]
	public async Task AnotherUserOrService_DiscardsThePartialSuccess(string user, string service)
	{
		await using AuthenticationSession session = await StartAsync(new()
		{
			Methods = [Method.Word(), Method.Word("other")],
			Policy = Requirements.Sequence("word", "other"),
		});
		Replies.Failure(await SendWordAsync(session, "yes"), partialSuccess: true);

		await session.Client.SendRequestAsync(user, "other", Text("yes"), Token, service);
		Replies.Failure(await session.Client.ReceiveAsync(Token));

		Replies.Failure(await session.Client.AuthenticateAsync(USER, "other", Text("yes"), Token));
		Replies.Failure(await SendWordAsync(session, "yes"), partialSuccess: true);
	}

	// Two entries of one method need two credentials; a method without a fingerprint cannot show that it got two.
	[Theory]
	[InlineData(null, null, false)]
	[InlineData("SHA256:a", "SHA256:a", false)]
	[InlineData("SHA256:a", "SHA256:b", true)]
	[Trait("Case", "TC-AUTHPK-021")]
	public async Task SameMethodTwice_NeedsTwoCredentials(string? first, string? second, bool succeeds)
	{
		Queue<string?> fingerprints = new([first, second]);
		Method key = new("word", (_, _) => ValueTask.FromResult(new SshServerAuthenticationResult
		{
			Decision = SshServerAuthenticationDecision.Accepted,
			KeyFingerprint = fingerprints.Dequeue(),
		}));
		await using AuthenticationSession session = await StartAsync(new() { Methods = [key], Policy = Requirements.Sequence("word", "word") });
		Replies.Failure(await SendWordAsync(session, "yes"), partialSuccess: true);

		SshMessage answer = await SendWordAsync(session, "yes");

		Assert.Equal(succeeds ? SshMessageNumbers.USERAUTH_SUCCESS : SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-AUTHPK-039")]
	public async Task LoginThatTheAuthorizationRefuses_DoesNotAuthenticate(bool throws)
	{
		ConcurrentQueue<SshAuthenticatedUser> asked = new();
		await using AuthenticationSession session = await StartAsync(new()
		{
			Methods = [Method.Word()],
			AuthorizeLogin = (user, _, _) =>
			{
				asked.Enqueue(user);

				return throws ? throw new InvalidOperationException() : ValueTask.FromResult(false);
			},
		});

		Replies.Failure(await SendWordAsync(session, "yes"));

		Assert.Equal(USER, Assert.Single(asked).UserName);
		Assert.False(session.Login.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-019")]
	public async Task Guard_IsToldEveryOutcome_AndItsRefusalDisconnects()
	{
		Guard guard = new(allowed: 2);
		Method word = Method.Word();
		await using AuthenticationSession session = await StartAsync(new() { Methods = [word], Guard = guard });
		Replies.Failure(await SendWordAsync(session, "no"));
		Replies.Failure(await SendWordAsync(session, "no"));

		await session.Client.SendRequestAsync(USER, "word", Text("yes"), Token);

		await AssertDisconnectedAsync(session, SshDisconnectReason.HostNotAllowedToConnect);
		Assert.Equal(2, word.Runs);
		Assert.Equal([SshServerAuthenticationDecision.Rejected, SshServerAuthenticationDecision.Rejected], guard.Outcomes);
		Assert.All(guard.Checked, static attempt => Assert.Equal((USER, "word"), (attempt.UserName, attempt.Method)));
	}

	private static byte[] Text(string value) => new PeerDataWriter().WriteString(value).ToArray();

	private Task<SshMessage> SendWordAsync(AuthenticationSession session, string word) =>
		session.Client.AuthenticateAsync(USER, "word", Text(word), Token);

	[Fact]
	[Trait("Case", "TC-CNSA-005")]
	public async Task Restriction_LeavesOnlyTheMethodsItAllows()
	{
		Requirements policy = new(static _ => new SshAuthenticationRequirement { AllowsNone = true, Sequences = [["word"], ["other"]] });
		await using AuthenticationSession session = await AuthenticationSession.StartAsync(
			_ => new() { Methods = [Method.Word(), Method.Word("other")], Policy = policy },
			Token,
			static builder => builder.ConfigureAlgorithms(static scope => scope.AddRestriction("test", new OnlyOther())));

		SshAuthenticationFailure listed = Replies.Failure(await session.Client.AuthenticateAsync(USER, "none", [], Token));
		Replies.Failure(await SendWordAsync(session, "yes"));
		Replies.Success(await session.Client.AuthenticateAsync(USER, "other", Text("yes"), Token));

		Assert.Equal(["other"], listed.Methods);
		Assert.Equal(["other"], (await session.Login).Methods);
	}

	private Task<AuthenticationSession> StartAsync(SshServerAuthenticationSettings settings) =>
		AuthenticationSession.StartAsync(_ => settings, Token);

	private async Task AssertDisconnectedAsync(AuthenticationSession session, SshDisconnectReason reason)
	{
		SshDisconnectedException ended = await Replies.DisconnectedAsync(session.Client, Token);

		Assert.Equal(reason, ended.Disconnect?.Reason);
		await Assert.ThrowsAnyAsync<SshException>(() => session.Login.WaitAsync(Token));
	}

	private sealed class OnlyOther : ISshRestriction
	{
		public string Name => "other";

		public bool AllowsAuthenticationMethod(string name) => name == "other";
	}

	private sealed class Method(
		string name,
		Func<ISshServerAuthenticationContext, CancellationToken, ValueTask<SshServerAuthenticationResult>> run) : ISshServerAuthenticationMethod
	{
		private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private int _runs;

		public string Name => name;

		public SshTransportProtections RequiredProtection => SshTransportProtections.None;

		public IReadOnlyList<SshMessageDeclaration> Messages { get; init; } = [];

		public int Runs => Volatile.Read(ref _runs);

		public Task Started => _started.Task;

		public Task Cancelled => _cancelled.Task;

		/// <summary>Passes when the field of the request is <c>yes</c>.</summary>
		public static Method Word(string name = "word") => new(name, static (context, _) =>
			ValueTask.FromResult(Verdict(new PeerDataReader(context.RequestFields).ReadText() == "yes")));

		/// <summary>Sends message 60 and passes when the client answers 61 with <c>yes</c>.</summary>
		public static Method Question() => new("word", static async (context, cancellationToken) =>
		{
			await context.SendAsync(new SshMessage(60, ReadOnlyMemory<byte>.Empty), cancellationToken);
			SshMessage answer = await context.ReceiveAsync(cancellationToken);

			return Verdict(new PeerDataReader(answer.Body).ReadText() == "yes");
		})
		{
			Messages = [new SshMessageDeclaration(60, SentByServer: true, MaximumCount: 1), new SshMessageDeclaration(61, SentByServer: false, MaximumCount: 1)],
		};

		public static Method Hanging(bool watchesItsToken)
		{
			Method? method = null;
			method = new Method("word", async (_, cancellationToken) =>
			{
				if (watchesItsToken)
				{
					// Never disposed: the delay is cancelled first and, resuming here, would take this callback away before it ran.
					cancellationToken.Register(() => method!._cancelled.TrySetResult());
				}

				method!._started.TrySetResult();
				await Task.Delay(Timeout.InfiniteTimeSpan, watchesItsToken ? cancellationToken : CancellationToken.None);

				return Verdict(true);
			});

			return method;
		}

		public ValueTask<SshServerAuthenticationResult> AuthenticateAsync(
			ISshServerAuthenticationContext context,
			CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _runs);

			return run(context, cancellationToken);
		}

		private static SshServerAuthenticationResult Verdict(bool passed) =>
			new() { Decision = passed ? SshServerAuthenticationDecision.Accepted : SshServerAuthenticationDecision.Rejected };
	}

	/// <summary>Lets the first attempts through and refuses the rest.</summary>
	private sealed class Guard(int allowed) : ISshAttemptGuard
	{
		public ConcurrentQueue<SshAuthenticationAttempt> Checked { get; } = new();

		public ConcurrentQueue<SshServerAuthenticationDecision> Outcomes { get; } = new();

		public ValueTask<SshAttemptVerdict> CheckAsync(SshAuthenticationAttempt attempt, CancellationToken cancellationToken = default)
		{
			Checked.Enqueue(attempt);

			return ValueTask.FromResult(new SshAttemptVerdict(Checked.Count <= allowed, TimeSpan.Zero));
		}

		public ValueTask RecordAsync(SshAuthenticationAttempt attempt, SshServerAuthenticationDecision outcome, CancellationToken cancellationToken = default)
		{
			Outcomes.Enqueue(outcome);

			return ValueTask.CompletedTask;
		}
	}
}
