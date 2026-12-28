// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>The <c>password</c> method of the server (RFC 4252 section 8), with the preparation of RFC 4013.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PasswordMethodTests : IDisposable
{
	private const string USER = AuthServer.USER;
	private const string PASSWORD = "correct-horse";
	private const string NEXT = "another-horse";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly PasswordStore _store = new PasswordStore().With(USER, PASSWORD);

	public PasswordMethodTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-AUTHPW-001")]
	[Trait("Case", "TC-AUTHPW-002")]
	public async Task Password_RightSucceeds_AndWrongFails_AndItsBufferIsCleared()
	{
		await using AuthenticationSession session = await StartAsync();

		Replies.Failure(await session.Client.PasswordAsync(USER, "wrong", Token));
		Replies.Success(await session.Client.PasswordAsync(USER, PASSWORD, Token));
		await session.Login;

		Assert.Equal(["wrong", PASSWORD], _store.Attempts.Select(static attempt => attempt.Password));
		Assert.All(_store.Attempts, static attempt => Assert.True(attempt.Buffer.Span.TrimStart('\0').IsEmpty));
	}

	[Theory]
	[InlineData("pe\u0301ss", "p\u00e9ss")]
	[InlineData("soft\u00adhyphen", "softhyphen")]
	[InlineData("no\u00a0break", "no break")]
	[InlineData("\u2163th", "IVth")]
	[InlineData("\u05d0\u0031\u05d1", "\u05d0\u0031\u05d1")]
	[Trait("Case", "TC-AUTHPW-005")]
	public async Task Password_IsPreparedBeforeItIsChecked(string sent, string prepared)
	{
		_store.With(USER, prepared);
		await using AuthenticationSession session = await StartAsync();

		Replies.Success(await session.Client.PasswordAsync(USER, sent, Token));
	}

	// Control, private use, non-character, tagging and direction characters, and text that mixes directions.
	[Theory]
	[InlineData("pass\u0007word")]
	[InlineData("pass\ue000word")]
	[InlineData("pass\ufdd0word")]
	[InlineData("pass\uffffword")]
	[InlineData("pass\u200eword")]
	[InlineData("pass\u2028word")]
	[InlineData("pass\U000E0041word")]
	[InlineData("\u05d0abc\u05d1")]
	[InlineData("\u0627\u0031")]
	[Trait("Case", "TC-AUTHPW-006")]
	public async Task Password_ThatTheProfileProhibits_FailsWithoutAComparison(string password)
	{
		_store.With(USER, password);
		await using AuthenticationSession session = await StartAsync();

		Replies.Failure(await session.Client.PasswordAsync(USER, password, Token));

		Assert.Empty(_store.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-007")]
	public async Task Password_ThatIsNotUtf8_FailsWithoutAComparison()
	{
		await using AuthenticationSession session = await StartAsync();

		Replies.Failure(await session.Client.AuthenticateAsync(USER, "password", Requests.Password([0x70, 0xff, 0xfe]), Token));

		Assert.Empty(_store.Attempts);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-AUTHPW-008")]
	public async Task Password_Empty_IsGivenToTheVerifierOnlyWhereThePolicyAllowsIt(bool allowed)
	{
		_store.With(USER, string.Empty);
		Requirements policy = new(_ => new SshAuthenticationRequirement { Sequences = [["password"]], AllowsEmptyPassword = allowed });
		await using AuthenticationSession session = await StartAsync(policy);

		SshMessage answer = await session.Client.PasswordAsync(USER, string.Empty, Token);

		Assert.Equal(allowed ? SshMessageNumbers.USERAUTH_SUCCESS : SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
		Assert.Equal(allowed, !_store.Attempts.IsEmpty);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-009")]
	public async Task Password_OfAnUnknownUser_IsCheckedAndAnsweredLikeAWrongOne()
	{
		await using AuthenticationSession session = await StartAsync();

		SshAuthenticationFailure wrong = Replies.Failure(await session.Client.PasswordAsync(USER, "wrong", Token));
		SshAuthenticationFailure nobody = Replies.Failure(await session.Client.PasswordAsync("mallory", "wrong", Token));

		Assert.Equal(wrong.Methods, nobody.Methods);
		Assert.Equal([USER, "mallory"], _store.Attempts.Select(static attempt => attempt.User));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-010")]
	public async Task Password_WithoutConfidentiality_IsNeitherListedNorChecked()
	{
		await using AuthenticationSession session = await StartAsync(
			algorithms: static ssh => ssh.ConfigureAlgorithms(UnprotectedCipher.WithoutConfidentiality));

		SshAuthenticationFailure failure = Replies.Failure(await session.Client.PasswordAsync(USER, PASSWORD, Token));

		Assert.DoesNotContain("password", failure.Methods);
		Assert.Empty(_store.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-011")]
	public async Task PasswordChange_WithoutIntegrity_IsRefused()
	{
		await using AuthenticationSession session = await StartAsync(
			algorithms: static ssh => ssh.ConfigureAlgorithms(UnprotectedCipher.EncryptedWithoutIntegrity));

		Assert.Equal(SshTransportProtections.Confidentiality, session.Server.Protection & ~SshTransportProtections.ServerAuthentication);
		Replies.Failure(await ChangeAsync(session, PASSWORD, NEXT));

		Assert.Equal(PASSWORD, _store.Passwords[USER]);
		Assert.Empty(_store.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-012")]
	[Trait("Case", "TC-AUTHPW-013")]
	public async Task ExpiredPassword_AsksForAChange_WhichThenAuthenticates()
	{
		_store.Expired[USER] = true;
		await using AuthenticationSession session = await StartAsync();

		SshMessage answer = await session.Client.PasswordAsync(USER, PASSWORD, Token);
		Assert.Equal(Replies.PASSWORD_CHANGE_REQUEST, answer.Number);
		Assert.Equal("Your password has expired.", SshAuthenticationMessages.ParsePasswordChangeRequest(answer).Prompt);
		Assert.False(session.Login.IsCompleted);

		Replies.Success(await ChangeAsync(session, PASSWORD, NEXT));

		Assert.Equal(NEXT, _store.Passwords[USER]);
		Assert.All(_store.Attempts, static attempt => Assert.True(attempt.Buffer.Span.TrimStart('\0').IsEmpty));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-013")]
	public async Task PasswordChangeRequest_IsNoPublicKeyQuery()
	{
		_store.Expired[USER] = true;
		await using AuthenticationSession session = await StartAsync(limits: new SshLimits { MaximumPublicKeyQueries = 1 });
		Assert.Equal(Replies.PASSWORD_CHANGE_REQUEST, (await session.Client.PasswordAsync(USER, PASSWORD, Token)).Number);

		Replies.Success(await ChangeAsync(session, PASSWORD, NEXT));
	}

	// Asking for another password costs no attempt, so it has a limit of its own.
	[Fact]
	[Trait("Case", "TC-AUTHPW-017")]
	public async Task PasswordChangeRequests_PastTheirLimit_Disconnect()
	{
		await using AuthenticationSession session = await StartAsync();

		int answered = await Replies.UntilDisconnectedAsync(
			11, _ => ChangeAsync(session, PASSWORD, string.Empty), Replies.PASSWORD_CHANGE_REQUEST);

		Assert.Equal(10, answered);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-014")]
	public async Task PasswordChange_NotAskedFor_Succeeds()
	{
		await using AuthenticationSession session = await StartAsync();

		Replies.Success(await ChangeAsync(session, PASSWORD, NEXT));

		Assert.Equal(NEXT, _store.Passwords[USER]);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-016")]
	public async Task PasswordChange_ThatIsNotPermitted_Fails()
	{
		PasswordStore store = new PasswordStore { PermitsChanges = false }.With(USER, PASSWORD);
		await using AuthenticationSession session = await AuthenticationSession.StartAsync(
			_ => new() { Methods = [new SshServerPasswordMethod(store, policy: null)] }, Token);

		Replies.Failure(await ChangeAsync(session, PASSWORD, NEXT));

		Assert.Equal(PASSWORD, store.Passwords[USER]);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-017")]
	public async Task PasswordChange_ToAnUnacceptablePassword_AsksAgain()
	{
		PasswordStore store = new PasswordStore { MinimumLength = 10 }.With(USER, PASSWORD);
		await using AuthenticationSession session = await AuthenticationSession.StartAsync(
			_ => new() { Methods = [new SshServerPasswordMethod(store, policy: null)] }, Token);

		SshMessage answer = await ChangeAsync(session, PASSWORD, "short");

		Assert.Equal(Replies.PASSWORD_CHANGE_REQUEST, answer.Number);
		Assert.Equal("The new password is too short.", SshAuthenticationMessages.ParsePasswordChangeRequest(answer).Prompt);
		Assert.Equal(PASSWORD, store.Passwords[USER]);
	}

	// A new password the profile prohibits could never be sent again, so it is not stored.
	[Theory]
	[InlineData("another\u0007horse")]
	[InlineData("")]
	[Trait("Case", "TC-AUTHPW-017")]
	public async Task PasswordChange_ToAPasswordThatCouldNotBeSent_AsksAgain_WithoutTheVerifier(string next)
	{
		await using AuthenticationSession session = await StartAsync();

		SshMessage answer = await ChangeAsync(session, PASSWORD, next);

		Assert.Equal(Replies.PASSWORD_CHANGE_REQUEST, answer.Number);
		Assert.Equal(PASSWORD, _store.Passwords[USER]);
		Assert.Empty(_store.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-019")]
	public async Task PasswordChange_WithAWrongOldPassword_FailsAndCounts()
	{
		await using AuthenticationSession session = await StartAsync(limits: new SshLimits { MaximumAuthenticationAttempts = 1 });

		Replies.Failure(await ChangeAsync(session, "wrong", NEXT));

		await Assert.ThrowsAsync<SshDisconnectedException>(() => session.Login.WaitAsync(Token));
		Assert.Equal(PASSWORD, _store.Passwords[USER]);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPW-024")]
	public async Task Password_NearThePacketLimit_IsChecked()
	{
		await using AuthenticationSession session = await StartAsync();
		string longest = new('a', 200_000);

		Replies.Failure(await session.Client.PasswordAsync(USER, longest, Token));

		Assert.Equal(longest.Length, Assert.Single(_store.Attempts).Password.Length);
	}

	private Task<SshMessage> ChangeAsync(AuthenticationSession session, string old, string next) =>
		session.Client.AuthenticateAsync(USER, "password", Requests.PasswordChange(old, next), Token);

	private Task<AuthenticationSession> StartAsync(
		ISshAuthenticationPolicy? policy = null,
		SshLimits? limits = null,
		Action<ISshBuilder>? algorithms = null) => AuthenticationSession.StartAsync(
			_ => new()
			{
				Methods = [new SshServerPasswordMethod(_store, policy)],
				Policy = policy,
				Limits = limits ?? new SshLimits(),
			},
			Token,
			algorithms);
}
