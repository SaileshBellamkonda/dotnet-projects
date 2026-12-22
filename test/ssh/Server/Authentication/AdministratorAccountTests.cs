// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using System.Security.Principal;

using GoldBull.Ssh.Server.Doubles;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>Which names the accounts of this computer make an administrator's, and what a lookup that fails does.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AdministratorAccountTests
{
	private const string NOBODY_HAS_IT = "no-such-account-7f3a";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-POLICY-008")]
	public void Linux_RootAndAccountsWithUserIdentifierZero_AreAdministrators()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Linux accounts.");

		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(0u, SshAdministratorAccounts.FindUserId("root"));
			Assert.NotEqual(0u, SshAdministratorAccounts.FindUserId("daemon"));
			Assert.Null(SshAdministratorAccounts.FindUserId(NOBODY_HAS_IT));
		}

		Assert.True(IsAdministrator("root"));
		Assert.True(IsAdministrator("Root"));
		Assert.False(IsAdministrator("daemon"));
		Assert.False(IsAdministrator(NOBODY_HAS_IT));
		// The one who runs the tests is an administrator exactly when the process has the identifier 0.
		Assert.Equal(Environment.IsPrivilegedProcess, IsAdministrator(Environment.UserName));
	}

	// No computer of the tests has a second account with the identifier 0, so the lookup is given.
	[Theory]
	[InlineData(0u, true)]
	[InlineData(1000u, false)]
	[InlineData(null, false)]
	[Trait("Case", "TC-POLICY-008")]
	public void Linux_AnAccountOfAnotherName_IsJudgedByItsUserIdentifier(uint? identifier, bool expected) =>
		Assert.Equal(expected, SshAdministratorAccounts.IsSuperUser("toor", _ => identifier, NullLogger.Instance));

	[Fact]
	[Trait("Case", "TC-POLICY-008")]
	public void Linux_AnAccountThatCannotBeLookedUp_IsTakenForAnAdministrators() =>
		Assert.True(SshAdministratorAccounts.IsSuperUser("alice", static _ => throw new IOException("No answer."), NullLogger.Instance));

	[Theory]
	[InlineData("Administrator")]
	[InlineData("ADMINISTRATOR")]
	[InlineData(@".\Administrator")]
	[InlineData(@"SOMEWHERE\Administrator")]
	[InlineData("Administrator@example.com")]
	[InlineData("Administrator. ")]
	[InlineData(@"NT AUTHORITY\SYSTEM")]
	[InlineData(@"BUILTIN\Administrators")]
	[Trait("Case", "TC-POLICY-008")]
	public void Windows_TheAdministratorUnderItsNames_IsOne(string userName)
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows accounts.");

		Assert.True(IsAdministrator(userName));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-008")]
	public void Windows_MembersOfTheAdministratorsGroup_AreAdministratorsAndOthersAreNot()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows accounts.");

		if (OperatingSystem.IsWindows())
		{
			using WindowsIdentity current = WindowsIdentity.GetCurrent();
			// A process without elevation keeps the group in its token, as one that only denies.
			bool member = current.Claims.Any(static claim => claim.Value == "S-1-5-32-544"
				&& claim.Type is ClaimTypes.GroupSid or ClaimTypes.DenyOnlySid);

			Assert.Equal(member, IsAdministrator(current.Name));
			Assert.Equal(member, IsAdministrator(Environment.UserName));
		}

		Assert.False(IsAdministrator("Guest"));
		Assert.False(IsAdministrator(NOBODY_HAS_IT));
		Assert.False(IsAdministrator(@"SOMEWHERE\" + NOBODY_HAS_IT));
	}

	[Theory]
	[InlineData("", false)]
	[InlineData("root\0x", true)]
	[InlineData("alice\0", true)]
	[Trait("Case", "TC-POLICY-008")]
	public void NameTheSystemWouldNotReadInFull_IsTakenForAnAdministrators(string userName, bool expected) =>
		Assert.Equal(expected, IsAdministrator(userName));

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-POLICY-008")]
	public async Task LookupThatFails_RefusesTheLogin_UnlessAdministratorsAreAllowed(bool allowed)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
		timeout.CancelAfter(TimeSpan.FromSeconds(20));
		PasswordStore passwords = new PasswordStore().With(AuthServer.USER, "correct-horse");
		await using AuthenticationSession session = await AuthenticationSession.StartAsync(
			_ => new SshServerAuthenticationSettings
			{
				Methods = [new SshServerPasswordMethod(passwords, policy: null)],
				Options = new SshServerOptions { AllowAdministratorLogin = allowed },
				IsAdministrator = static _ => throw new InvalidOperationException("The directory does not answer."),
			},
			timeout.Token);

		SshMessage answer = await session.Client.PasswordAsync(AuthServer.USER, "correct-horse", timeout.Token);

		Assert.Equal(allowed ? SshMessageNumbers.USERAUTH_SUCCESS : SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
	}

	private static bool IsAdministrator(string userName) => SshAdministratorAccounts.IsAdministrator(userName, NullLogger.Instance);
}
