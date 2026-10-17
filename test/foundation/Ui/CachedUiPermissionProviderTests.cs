// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Components.Authorization;

namespace GoldBull.Ui;

/// <summary>
/// Covers what <see cref="CachedUiPermissionProvider"/> keeps, and what makes it look up again.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class CachedUiPermissionProviderTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OneLookup_AnswersEveryQuestion()
	{
		using StubPermissions permissions = new(new StubAuthentication(User("alice")));

		Assert.True(await AskAsync(permissions, "alice").ConfigureAwait(true));
		Assert.False(await AskAsync(permissions, "bob").ConfigureAwait(true));
		Assert.Equal(1, permissions.Lookups);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AFailedLookup_IsNotKept()
	{
		using StubPermissions permissions = new(new StubAuthentication(User("alice")));
		permissions.Answer = static _ => throw new HttpRequestException("The API is not reachable.");

		await Assert.ThrowsAsync<HttpRequestException>(() => AskAsync(permissions, "alice")).ConfigureAwait(true);
		permissions.Answer = static _ => Granting("alice");

		Assert.True(await AskAsync(permissions, "alice").ConfigureAwait(true));
		Assert.Equal(2, permissions.Lookups);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACancelledLookup_IsNotKept()
	{
		using StubPermissions permissions = new(new StubAuthentication(User("alice")));
		permissions.Answer = static _ => Task.FromCanceled<IReadOnlySet<string>>(new CancellationToken(canceled: true));

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AskAsync(permissions, "alice")).ConfigureAwait(true);
		permissions.Answer = static _ => Granting("alice");

		Assert.True(await AskAsync(permissions, "alice").ConfigureAwait(true));
		Assert.Equal(2, permissions.Lookups);
	}

	[Fact(Timeout = 30_000)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ALookupThatTakesTooLong_FailsAndIsNotKept()
	{
		using StubPermissions permissions = new(new StubAuthentication(User("alice"))) { Limit = TimeSpan.FromMilliseconds(100) };
		// Never answers, and ignores the token it is given: a backend that hangs.
		permissions.Answer = static _ => new TaskCompletionSource<IReadOnlySet<string>>(TaskCreationOptions.RunContinuationsAsynchronously).Task;

		await Assert.ThrowsAsync<TimeoutException>(() => permissions.IsGrantedAsync("alice", Xunit.TestContext.Current.CancellationToken).AsTask()).ConfigureAwait(true);
		permissions.Answer = static _ => Granting("alice");

		Assert.True(await AskAsync(permissions, "alice").ConfigureAwait(true));
		Assert.Equal(2, permissions.Lookups);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallerThatStopsWaiting_LeavesTheLookupToTheOthers()
	{
		using StubPermissions permissions = new(new StubAuthentication(User("alice")));
		TaskCompletionSource<IReadOnlySet<string>> lookup = new(TaskCreationOptions.RunContinuationsAsynchronously);
		permissions.Answer = _ => lookup.Task;
		using CancellationTokenSource impatient = new();

		Task<bool> abandoned = permissions.IsGrantedAsync("alice", impatient.Token).AsTask();
		Task<bool> patient = permissions.IsGrantedAsync("alice", Xunit.TestContext.Current.CancellationToken).AsTask();
		await impatient.CancelAsync().ConfigureAwait(true);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned).ConfigureAwait(true);
		lookup.SetResult(new HashSet<string>(StringComparer.Ordinal) { "alice" });

		Assert.True(await patient.ConfigureAwait(true));
		Assert.Equal(1, permissions.Lookups);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AChangeOfTheAuthenticationState_DropsWhatWasKept()
	{
		StubAuthentication authentication = new(User("alice"));
		using StubPermissions permissions = new(authentication);
		int changes = 0;
		permissions.Changed += (_, _) => changes++;
		Assert.False(await AskAsync(permissions, "approve").ConfigureAwait(true));

		// The same user signs in again and may now do more.
		permissions.Answer = static _ => Granting("approve");
		authentication.SignIn(User("alice"));

		Assert.Equal(1, changes);
		Assert.True(await AskAsync(permissions, "approve").ConfigureAwait(true));
		Assert.Equal(2, permissions.Lookups);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnotherIdentity_IsNeverAnsweredFromWhatWasKept()
	{
		StubAuthentication authentication = new(User("alice"));
		using StubPermissions permissions = new(authentication);
		Assert.True(await AskAsync(permissions, "alice").ConfigureAwait(true));

		authentication.SwitchWithoutNotice(User("bob"));

		Assert.False(await AskAsync(permissions, "alice").ConfigureAwait(true));
		Assert.True(await AskAsync(permissions, "bob").ConfigureAwait(true));
		Assert.Equal(2, permissions.Lookups);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnAnswerOvertakenByAnInvalidation_IsAskedAgain()
	{
		using StubPermissions permissions = new(new StubAuthentication(User("alice")));
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<IReadOnlySet<string>> outdated = new(TaskCreationOptions.RunContinuationsAsynchronously);
		permissions.Answer = _ =>
		{
			started.SetResult();
			return outdated.Task;
		};

		Task<bool> question = permissions.IsGrantedAsync("fresh", Xunit.TestContext.Current.CancellationToken).AsTask();
		await started.Task.WaitAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		permissions.Answer = static _ => Granting("fresh");
		permissions.Invalidate();
		outdated.SetResult(new HashSet<string>(StringComparer.Ordinal) { "outdated" });

		Assert.True(await question.ConfigureAwait(true));
		Assert.Equal(2, permissions.Lookups);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ALookupThatNeedsNoWaiting_AnswersAtOnce()
	{
		using StubPermissions permissions = new(new StubAuthentication(User("alice")));

		Task<bool> answer = permissions.IsGrantedAsync("alice", Xunit.TestContext.Current.CancellationToken).AsTask();

		Assert.True(answer.IsCompletedSuccessfully);
	}

	private static Task<bool> AskAsync(StubPermissions permissions, string permission)
		=> permissions.IsGrantedAsync(permission, Xunit.TestContext.Current.CancellationToken).AsTask();

	private static Task<IReadOnlySet<string>> Granting(string permission)
		=> Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal) { permission });

	private static ClaimsPrincipal User(string name)
		=> new(new ClaimsIdentity([new Claim("sub", name), new Claim(ClaimTypes.Name, name)], "test"));

	/// <summary>Grants each user, unless told otherwise, the one permission that carries the user's name.</summary>
	private sealed class StubPermissions(AuthenticationStateProvider authentication) : CachedUiPermissionProvider(authentication)
	{
		public override string ModuleId => "test";

		public int Lookups { get; private set; }

		public TimeSpan Limit { get; init; } = TimeSpan.FromSeconds(30);

		protected override TimeSpan LookupTimeout => Limit;

		public Func<ClaimsPrincipal, Task<IReadOnlySet<string>>> Answer { get; set; } = static user => Granting(user.Identity!.Name!);

		protected override Task<IReadOnlySet<string>> LoadPermissionsAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
		{
			Lookups++;

			return Answer(user);
		}
	}

	private sealed class StubAuthentication(ClaimsPrincipal initial) : AuthenticationStateProvider
	{
		private ClaimsPrincipal _user = initial;

		public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(_user));

		public void SignIn(ClaimsPrincipal user)
		{
			_user = user;
			NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
		}

		public void SwitchWithoutNotice(ClaimsPrincipal user) => _user = user;
	}
}
