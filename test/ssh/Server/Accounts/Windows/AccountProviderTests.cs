// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Tests of the names and the lookup of Windows accounts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WindowsAccountProviderTests
{
	// One domain separator at most; a user principal name has an '@'. The parts are those a user name may have.
	[Trait("Case", "TC-ACCOUNTS-159")]
	[Theory]
	[InlineData("alice", "alice", null, false)]
	[InlineData(".\\alice", "alice", null, false)]
	[InlineData("CORP\\alice", "alice", "CORP", false)]
	[InlineData("alice@corp.example", "alice", "corp.example", true)]
	[InlineData("first last", "first last", null, false)]
	public void Parse_GivesThePartsOfAName(string name, string user, string? domain, bool principal) =>
		Assert.Equal(new SshWindowsAccountName(user, domain, principal), SshWindowsAccountName.Parse(name));

	// The system drops dots and spaces at the ends of a name, and the other characters are not of names.
	[Trait("Case", "TC-ACCOUNTS-159")]
	[Theory]
	[InlineData("")]
	[InlineData("a\0b")]
	[InlineData("a\nb")]
	[InlineData("a\\b\\c")]
	[InlineData("\\alice")]
	[InlineData("CORP\\")]
	[InlineData("@corp")]
	[InlineData("alice@")]
	[InlineData("a@b@c")]
	[InlineData("alice.")]
	[InlineData(" alice")]
	[InlineData("..")]
	[InlineData("a/b")]
	[InlineData("a:b")]
	[InlineData("a*")]
	public void Parse_RefusesWhatIsNotAName(string name) => Assert.Null(SshWindowsAccountName.Parse(name));

	// Every way of writing a local account gives one account, known by its SID, with the name of the system and its groups.
	[Trait("Case", "TC-ACCOUNTS-160")]
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	public async Task Find_ALocalAccount_IsOneAccountHoweverItIsWritten()
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		SshWindowsAccountProvider provider = new(new SshOperatingSystemAccountOptions());
		string?[] written = [account.Name, account.Name.ToUpperInvariant(), ".\\" + account.Name, Environment.MachineName + "\\" + account.Name];

		SshAccount first = Assert.IsType<SshAccount>(await provider.FindAsync(account.Name, TestContext.Current.CancellationToken));

		foreach (string? name in written)
		{
			SshAccount? found = await provider.FindAsync(name!, TestContext.Current.CancellationToken);
			Assert.Equal((first.Name, first.Id), (found?.Name, found?.Id));
		}

		Assert.Equal(account.Name, first.Name);
		Assert.StartsWith("S-1-5-21-", first.Id, StringComparison.Ordinal);
		Assert.Contains(first.Groups, static group => group.Id == "S-1-5-32-545");
		Assert.False(SshWindowsAccountPolicy.IsAdministrator(first));
	}

	// A user principal name is one of a domain, and a local account has none; only a user is an account.
	[Trait("Case", "TC-ACCOUNTS-161")]
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	public async Task Find_WhatIsNotAUserAccountOfTheForm_FindsNothing()
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		SshWindowsAccountProvider provider = new(new SshOperatingSystemAccountOptions());
		string machine = Environment.MachineName;
		string[] names = [account.Name + "@" + machine, "SYSTEM", "NT AUTHORITY\\SYSTEM", "Administrators", "Users", machine, "gbssh-none"];

		foreach (string name in names)
		{
			SshAccount? found = await provider.FindAsync(name, TestContext.Current.CancellationToken);
			Assert.True(found is null, $"{name} was found as {found?.Name}.");
		}
	}

	// A member of the administrators is known as one before any logon.
	[Trait("Case", "TC-ACCOUNTS-162")]
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[SupportedOSPlatform("windows")]
	public void Find_AnAdministrator_HasTheGroup()
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create(administrator: true);

		Assert.True(SshWindowsAccountPolicy.IsAdministrator(account.Account));
	}
}
