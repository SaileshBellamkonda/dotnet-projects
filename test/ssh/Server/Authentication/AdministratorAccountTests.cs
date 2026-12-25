// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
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

	// The real lookup, against every account the file of this computer lists: one of another name with the identifier 0
	// would be judged by what is read here.
	[Fact]
	[Trait("Case", "TC-POLICY-008")]
	public void Linux_EveryLocalAccount_IsJudgedByTheUserIdentifierTheSystemLists()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Linux accounts.");

		string[][] accounts = [.. File.ReadLines("/etc/passwd").Select(static line => line.Split(':'))
			.Where(static fields => fields.Length > 3 && fields[0] is [not ('#' or '+' or '-'), ..])];

		// Where each account's identifier is also its group's, reading the wrong one of the two would not show.
		Assert.Contains(accounts, static fields => fields[2] != fields[3]);

		foreach (string[] fields in accounts)
		{
			if (!OperatingSystem.IsWindows())
			{
				Assert.Equal(uint.Parse(fields[2], CultureInfo.InvariantCulture), SshAdministratorAccounts.FindUserId(fields[0]));
			}

			Assert.Equal(fields[2] == "0", IsAdministrator(fields[0]));
		}
	}

	// The name has mapped to an account by the time the groups are asked for, so an answer that does not list them, that
	// of an unknown user included, leaves an administrator possible.
	[Theory]
	[InlineData(0, "Users", false)]
	[InlineData(0, "Users,administrators", true)]
	[InlineData(2221, "", true)]
	[InlineData(5, "", true)]
	[Trait("Case", "TC-POLICY-008")]
	public void Windows_AnAnswerAboutTheGroups_ClearsAnAccountOnlyWhenItListsThem(int error, string groups, bool expected)
	{
		ArgumentNullException.ThrowIfNull(groups);

		Assert.Equal(expected, SshAdministratorAccounts.IsAmongAdministrators(
			error, groups.Split(',', StringSplitOptions.RemoveEmptyEntries), "Administrators", NullLogger.Instance));
	}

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
