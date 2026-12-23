// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Defence;

/// <summary>The built-in attempt guard, asked directly.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 4.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AttemptGuardTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-DEFENCE-013")]
	public async Task Failures_UpToTheLimit_LockTheSourceForTheDuration()
	{
		SshAttemptGuard guard = new(new SshServerDefenceOptions { LockoutFailures = 3 }, _time);
		await FailAsync(guard, "192.0.2.1", 2);
		Assert.True(await IsAllowedAsync(guard, "192.0.2.1"));

		await FailAsync(guard, "192.0.2.1", 1);

		Assert.False(await IsAllowedAsync(guard, "192.0.2.1"));
		Assert.True(await IsAllowedAsync(guard, "192.0.2.2"));
		_time.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1));
		Assert.False(await IsAllowedAsync(guard, "192.0.2.1"));
		_time.Advance(TimeSpan.FromSeconds(1));
		Assert.True(await IsAllowedAsync(guard, "192.0.2.1"));

		// The failures that locked it do not count again.
		await FailAsync(guard, "192.0.2.1", 2);
		Assert.True(await IsAllowedAsync(guard, "192.0.2.1"));
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-014")]
	public async Task Failures_OlderThanTheWindow_DoNotCount()
	{
		SshAttemptGuard guard = new(new SshServerDefenceOptions { LockoutFailures = 3 }, _time);
		await FailAsync(guard, "192.0.2.1", 1);
		_time.Advance(TimeSpan.FromMinutes(6));
		await FailAsync(guard, "192.0.2.1", 1);
		_time.Advance(TimeSpan.FromMinutes(5));

		// The first is eleven minutes old, the second five.
		await FailAsync(guard, "192.0.2.1", 1);
		Assert.True(await IsAllowedAsync(guard, "192.0.2.1"));

		await FailAsync(guard, "192.0.2.1", 1);
		Assert.False(await IsAllowedAsync(guard, "192.0.2.1"));
	}

	[Theory]
	[InlineData(SshServerAuthenticationDecision.Accepted)]
	[InlineData(SshServerAuthenticationDecision.Answered)]
	[Trait("Case", "TC-DEFENCE-021")]
	public async Task AnythingButARejection_CountsNoFailureAndClearsNone(SshServerAuthenticationDecision outcome)
	{
		SshAttemptGuard guard = new(new SshServerDefenceOptions { LockoutFailures = 2 }, _time);
		await FailAsync(guard, "192.0.2.1", 1);

		await guard.RecordAsync(Attempt("192.0.2.1", "alice"), outcome, Token);
		Assert.True(await IsAllowedAsync(guard, "192.0.2.1"));

		await FailAsync(guard, "192.0.2.1", 1);
		Assert.False(await IsAllowedAsync(guard, "192.0.2.1"));
	}

	[Theory]
	[InlineData("192.0.2.1", "::ffff:192.0.2.1")]
	[InlineData("2001:db8:0:1::1", "2001:db8:0:1:ffff::2")]
	[Trait("Case", "TC-DEFENCE-005")]
	public async Task AddressesOfOneSource_AreCountedTogether(string first, string second)
	{
		SshAttemptGuard guard = new(new SshServerDefenceOptions { LockoutFailures = 2 }, _time);

		await FailAsync(guard, first, 1);
		await FailAsync(guard, second, 1);

		Assert.False(await IsAllowedAsync(guard, first));
		Assert.False(await IsAllowedAsync(guard, second));
		Assert.True(await IsAllowedAsync(guard, "2001:db8:0:2::1"));
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-016")]
	public async Task FailuresForOneAccount_DelayItAndNeverBlockIt()
	{
		SshAttemptGuard guard = new(new SshServerDefenceOptions { AccountFailureThreshold = 3 }, _time);

		for (int i = 0; i < 3; i++)
		{
			await guard.RecordAsync(Attempt($"198.51.100.{i}", "alice"), SshServerAuthenticationDecision.Rejected, Token);
		}

		Assert.Equal(TimeSpan.Zero, (await guard.CheckAsync(Attempt("192.0.2.1", "alice"), Token)).Delay);
		await guard.RecordAsync(Attempt("198.51.100.3", "alice"), SshServerAuthenticationDecision.Rejected, Token);

		Assert.Equal(new SshAttemptVerdict(true, TimeSpan.FromSeconds(2)), await guard.CheckAsync(Attempt("192.0.2.1", "alice"), Token));
		Assert.Equal(TimeSpan.Zero, (await guard.CheckAsync(Attempt("192.0.2.1", "bob"), Token)).Delay);
		_time.Advance(TimeSpan.FromMinutes(10));
		Assert.Equal(TimeSpan.Zero, (await guard.CheckAsync(Attempt("192.0.2.1", "alice"), Token)).Delay);
	}

	// Where names are not told apart by case, another spelling must not be another account to count.
	[Fact]
	[Trait("Case", "TC-DEFENCE-016")]
	public async Task FailuresUnderAnotherCase_CountForTheSameAccount()
	{
		SshAttemptGuard guard = new(new SshServerDefenceOptions { AccountFailureThreshold = 3 }, _time);
		string[] spellings = ["alice", "Alice", "ALICE", "aLiCe"];

		for (int i = 0; i < spellings.Length; i++)
		{
			await guard.RecordAsync(Attempt($"198.51.100.{i}", spellings[i]), SshServerAuthenticationDecision.Rejected, Token);
		}

		Assert.Equal(TimeSpan.FromSeconds(2), (await guard.CheckAsync(Attempt("192.0.2.1", "alicE"), Token)).Delay);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-017")]
	public async Task State_StaysWithinItsBoundAndALockIsKept()
	{
		SshAttemptGuard guard = new(new SshServerDefenceOptions { MaximumTrackedEntries = 20, LockoutFailures = 2 }, _time);
		await FailAsync(guard, "192.0.2.1", 2);

		for (int i = 0; i < 200; i++)
		{
			await guard.RecordAsync(Attempt($"198.51.100.{i}", $"user-{i}"), SshServerAuthenticationDecision.Rejected, Token);
			Assert.InRange(guard.TrackedEntries, 1, 20);
		}

		Assert.False(await IsAllowedAsync(guard, "192.0.2.1"));
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-017")]
	public async Task State_OfLocksAlone_DropsTheOldestLock()
	{
		SshAttemptGuard guard = new(new SshServerDefenceOptions { MaximumTrackedEntries = 2, LockoutFailures = 1 }, _time);

		for (int i = 1; i <= 3; i++)
		{
			await guard.RecordAsync(Attempt($"192.0.2.{i}", null), SshServerAuthenticationDecision.Rejected, Token);
		}

		Assert.Equal(2, guard.TrackedEntries);
		Assert.True(await IsAllowedAsync(guard, "192.0.2.1"));
		Assert.False(await IsAllowedAsync(guard, "192.0.2.2"));
		Assert.False(await IsAllowedAsync(guard, "192.0.2.3"));
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-017")]
	public async Task State_ThatHasExpired_IsForgotten()
	{
		SshAttemptGuard guard = new(new SshServerDefenceOptions { LockoutFailures = 2 }, _time);
		await FailAsync(guard, "192.0.2.1", 2);
		await FailAsync(guard, "192.0.2.2", 1);
		_time.Advance(TimeSpan.FromMinutes(20));

		await FailAsync(guard, "192.0.2.3", 1);

		// The new source and the account it named.
		Assert.Equal(2, guard.TrackedEntries);
	}

	private static SshAuthenticationAttempt Attempt(string address, string? user) => new()
	{
		RemoteEndPoint = new IPEndPoint(IPAddress.Parse(address), 50000),
		UserName = user,
		Method = "password",
	};

	private static async Task FailAsync(SshAttemptGuard guard, string address, int count)
	{
		for (int i = 0; i < count; i++)
		{
			await guard.RecordAsync(Attempt(address, "alice"), SshServerAuthenticationDecision.Rejected, Token);
		}
	}

	private static async Task<bool> IsAllowedAsync(SshAttemptGuard guard, string address) =>
		(await guard.CheckAsync(new SshAuthenticationAttempt { RemoteEndPoint = new IPEndPoint(IPAddress.Parse(address), 1) }, Token)).Allowed;
}
