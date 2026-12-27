// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Tests of the account checks and of the rules of a Windows login.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WindowsAccountCheckTests
{
	private static readonly DateTimeOffset Now = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

	// The flags of USER_INFO_3, its expiry in seconds since 1970 (all ones for never) and password_expired.
	[Trait("Case", "TC-ACCOUNTS-167")]
	[Theory]
	[SupportedOSPlatform("windows")]
	[InlineData(0x201u, uint.MaxValue, false, null)]
	[InlineData(0x203u, uint.MaxValue, false, "The account is disabled.")]
	[InlineData(0x211u, uint.MaxValue, false, "The account is locked out.")]
	[InlineData(0x201u, 100u, false, "The account has expired.")]
	[InlineData(0x201u, uint.MaxValue, true, "The password has expired.")]
	[InlineData(0x800201u, uint.MaxValue, false, "The password has expired.")]
	public void Refusal_FollowsTheFlags(uint flags, uint expires, bool passwordExpired, string? refusal)
	{
		WindowsTests.SkipUnlessWindows();

		Assert.Equal(refusal, SshWindowsAccountChecks.Refusal(flags, expires, passwordExpired, Now));
	}

	// Three refusals or running checks at most within half an hour; an accepted password forgets them.
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-181")]
	public void PasswordFailures_AreBoundedPerAccount()
	{
		Clock clock = new();
		SshWindowsPasswordFailures failures = new(clock);

		for (int i = 0; i < SshWindowsPasswordFailures.MOST; i++)
		{
			Assert.True(failures.TryBegin("a"));
		}

		// Those still being checked count, and another account is not held back.
		Assert.False(failures.TryBegin("a"));
		Assert.True(failures.TryBegin("b"));

		failures.End("a", accepted: false);
		failures.End("a", accepted: false);
		failures.End("a", accepted: null);
		Assert.True(failures.TryBegin("a"));
		failures.End("a", accepted: false);
		Assert.False(failures.TryBegin("a"));

		clock.Now += SshWindowsPasswordFailures.Window;
		Assert.True(failures.TryBegin("a"));
		failures.End("a", accepted: false);
		Assert.True(failures.TryBegin("a"));
		failures.End("a", accepted: true);

		for (int i = 0; i < SshWindowsPasswordFailures.MOST; i++)
		{
			Assert.True(failures.TryBegin("a"));
		}
	}

	// Wrong passwords through the policy stop reaching the system before it locks the account, the right one included.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-181")]
	[SupportedOSPlatform("windows")]
	public async Task Login_AfterRefusedPasswords_ChecksNoMore()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using TestAccount test = TestAccount.Create();
		SshOperatingSystemAccountOptions options = new();
		SshWindowsAccountPolicy policy = new(new SshWindowsAccountProvider(options), options);
		SshPasswordAttempt wrong = new() { UserName = test.Name, Password = "wrong".AsMemory() };

		for (int i = 0; i < SshWindowsPasswordFailures.MOST; i++)
		{
			await using ISshAccountLogin login = policy.BeginLogin();
			SshPasswordVerification refused = await login.VerifyAsync(wrong, cancellationToken);
			Assert.Contains("1326", refused.Reason, StringComparison.Ordinal);
		}

		await using ISshAccountLogin after = policy.BeginLogin();
		SshPasswordVerification bounded = await after.VerifyAsync(Attempt(test), cancellationToken);
		Assert.Equal((SshPasswordStatus.Rejected, "Too many passwords of the account were refused lately."), (bounded.Status, bounded.Reason));
	}

	// An administrator logs in only when it is named, and then by a key or Kerberos, never by a password.
	[Trait("Case", "TC-ACCOUNTS-169")]
	[Theory]
	[SupportedOSPlatform("windows")]
	[InlineData(false, "password", true)]
	[InlineData(true, "publickey", true)]
	[InlineData(true, "gssapi-with-mic", true)]
	[InlineData(true, "password", false)]
	[InlineData(true, "keyboard-interactive", false)]
	public void AllowsLogin_HoldsAdministratorsToAKey(bool administrator, string method, bool allowed)
	{
		WindowsTests.SkipUnlessWindows();
		SshOperatingSystemAccountOptions options = new();
		options.PrivilegedAccounts.Add("Alice");
		SshWindowsAccountPolicy policy = new(new SshWindowsAccountProvider(options), options);
		SshAccount account = new() { Name = "alice", Id = "S-1-5-21-1-2-3-1001", HomeDirectory = "", Shell = "cmd.exe", Groups = [] };

		Assert.Equal(allowed, policy.AllowsLogin(account, administrator, [method]));
		Assert.Equal(!administrator, policy.AllowsLogin(account, administrator, []));
	}

	// Every state refuses a login by key and by password, with its reason, though a logon without a password succeeds for
	// an expired password.
	[Trait("Case", "TC-ACCOUNTS-168")]
	[Theory]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	[InlineData("none", null)]
	[InlineData("disabled", "The account is disabled.")]
	[InlineData("expired", "The account has expired.")]
	[InlineData("password", "The password has expired.")]
	public async Task Login_OfARestrictedAccount_IsRefused(string state, string? refusal)
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount test = TestAccount.Create();

		switch (state)
		{
			case "disabled":
				test.Disable();
				break;
			case "expired":
				test.ExpireYesterday();
				break;
			case "password":
				test.ExpirePassword();
				break;
		}

		await DemandAsync(test, refusal);
	}

	// An account that too many wrong passwords locked, under a policy that is set for the test and put back.
	[Trait("Case", "TC-ACCOUNTS-168")]
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	public async Task Login_OfALockedAccount_IsRefused()
	{
		WindowsTests.SkipUnlessSystem();
		Assert.Equal(0, GetModals(null, 3, out nint buffer));
		Lockout original = Marshal.PtrToStructure<Lockout>(buffer);
		_ = Free(buffer);
		Lockout strict = new() { Duration = 1800, Window = 1800, Threshold = 3 };
		using TestAccount test = TestAccount.Create();
		Assert.Equal(0, SetModals(null, 3, in strict, out _));

		try
		{
			SshAccount account = test.Account;

			for (int i = 0; i < 5; i++)
			{
				_ = Assert.Throws<IOException>(() => SshWindowsTokens.LogOnWithPassword(account, "wrong-" + Guid.NewGuid()));
			}

			await DemandAsync(test, "The account is locked out.");
		}
		finally
		{
			Assert.Equal(0, SetModals(null, 3, in original, out _));
		}
	}

	// A named administrator logs in by key with a limited token and not by password; one that is not named not at all.
	// The number of logins of one account is bounded, and a login gives its place back.
	[Trait("Case", "TC-ACCOUNTS-170")]
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	public async Task Login_OfAnAdministrator_NeedsItsName()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using TestAccount test = TestAccount.Create(administrator: true);
		SshOperatingSystemAccountOptions options = new() { MaximumConnectionsPerAccount = 1 };
		SshWindowsAccountPolicy policy = new(new SshWindowsAccountProvider(options), options);
		SshAuthenticatedUser user = new() { UserName = test.Name, Account = test.Account, Methods = ["publickey"] };

		await using (ISshAccountLogin login = policy.BeginLogin())
		{
			Assert.NotNull(await login.FindRefusalAsync(user, cancellationToken));
		}

		options.PrivilegedAccounts.Add(test.Name);

		await using (ISshAccountLogin login = policy.BeginLogin())
		{
			SshPasswordVerification password = await login.VerifyAsync(Attempt(test), cancellationToken);
			Assert.Equal(SshPasswordStatus.Rejected, password.Status);
			Assert.Null(await login.FindRefusalAsync(user, cancellationToken));
			Assert.True(((SshWindowsAccountPolicy.Login)login).Admitted!.IsAdministrator);

			await using ISshAccountLogin second = policy.BeginLogin();
			Assert.Equal("The account is logged in as often as it may be.", await second.FindRefusalAsync(user, cancellationToken));
		}

		await using ISshAccountLogin after = policy.BeginLogin();
		Assert.Null(await after.FindRefusalAsync(user, cancellationToken));
	}

	[SupportedOSPlatform("windows")]
	private static SshPasswordAttempt Attempt(TestAccount test) => new()
	{
		UserName = test.Name,
		Password = test.Password.AsMemory(),
	};

	[SupportedOSPlatform("windows")]
	private static async Task DemandAsync(TestAccount test, string? refusal)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		SshOperatingSystemAccountOptions options = new();
		SshWindowsAccountPolicy policy = new(new SshWindowsAccountProvider(options), options);
		SshAuthenticatedUser user = new() { UserName = test.Name, Account = test.Account, Methods = ["publickey"] };

		await using (ISshAccountLogin byKey = policy.BeginLogin())
		{
			Assert.Equal(refusal, await byKey.FindRefusalAsync(user, cancellationToken));
		}

		await using ISshAccountLogin byPassword = policy.BeginLogin();
		SshPasswordVerification verification = await byPassword.VerifyAsync(Attempt(test), cancellationToken);
		// The system refuses the password itself for each of the states.
		Assert.True(
			(verification.Status == SshPasswordStatus.Accepted) == (refusal is null),
			$"{verification.Status}: {verification.Reason}");
	}

	// Stands still until a test moves it.
	private sealed class Clock : TimeProvider
	{
		public DateTimeOffset Now { get; set; } = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

		public override DateTimeOffset GetUtcNow() => Now;
	}

	// USER_MODALS_INFO_3.
	[StructLayout(LayoutKind.Sequential)]
	private struct Lockout
	{
		public uint Duration;
		public uint Window;
		public uint Threshold;
	}

	[LibraryImport("netapi32.dll", EntryPoint = "NetUserModalsGet", StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial int GetModals(string? server, int level, out nint buffer);

	[LibraryImport("netapi32.dll", EntryPoint = "NetUserModalsSet", StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial int SetModals(string? server, int level, in Lockout information, out uint parameter);

	[LibraryImport("netapi32.dll", EntryPoint = "NetApiBufferFree")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial int Free(nint buffer);
}
