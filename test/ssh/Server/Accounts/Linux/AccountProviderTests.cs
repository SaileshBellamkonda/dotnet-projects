// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.Versioning;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>Login names are resolved by the system.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
public sealed class AccountProviderTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static SshLinuxAccountProvider Provider(params string[] privileged)
	{
		SshOperatingSystemAccountOptions options = new();

		foreach (string name in privileged)
		{
			options.PrivilegedAccounts.Add(name);
		}

		return new SshLinuxAccountProvider(options);
	}

	/// <summary>TC-ACCOUNTS-003: a name that no account can have is refused without asking the system.</summary>
	/// <param name="name">The name.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[Trait("Case", "TC-ACCOUNTS-003")]
	[InlineData("")]
	[InlineData("ro\0ot")]
	[InlineData("root\0")]
	[InlineData("root\n")]
	[InlineData("ro\u0001ot")]
	[InlineData("ro\u007fot")]
	[InlineData("ro\u0085ot")]
	[InlineData("root:x")]
	[InlineData("..")]
	[InlineData("a/b")]
	public async Task AccountProvider_MalformedName_IsNoAccount(string name)
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");

		ArgumentNullException.ThrowIfNull(name);
		Assert.False(SshLinuxAccountProvider.IsAccountName(name));
		Assert.Null(await Provider().FindAsync(name, Token));
	}

	/// <summary>TC-ACCOUNTS-004: a name longer than a login name can be is refused.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-004")]
	public async Task AccountProvider_OverLongName_IsNoAccount()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");

		Assert.True(SshLinuxAccountProvider.IsAccountName(new string('a', 255)));
		Assert.False(SshLinuxAccountProvider.IsAccountName(new string('a', 256)));
		// Half of a surrogate pair, which is not text.
		Assert.False(SshLinuxAccountProvider.IsAccountName("ro" + (char)0xD800 + "ot"));
		// 128 characters of two bytes each.
		Assert.False(SshLinuxAccountProvider.IsAccountName(new string('\u00e9', 128)));
		Assert.Null(await Provider().FindAsync(new string('a', 100_000), Token));
	}

	/// <summary>TC-ACCOUNTS-005: an account resolves with its ids, home, shell and groups, the primary one first.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-005")]
	public async Task AccountProvider_ExistingAccount_HasHomeShellAndGroups()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");
		string[] line = (await File.ReadAllLinesAsync("/etc/passwd", Token))
			.Select(static entry => entry.Split(':'))
			.First(static entry => entry[0] == "root");

		SshAccount? account = await Provider().FindAsync("root", Token);

		Assert.NotNull(account);
		Assert.Equal("root", account.Name);
		Assert.Equal("0", account.Id);
		Assert.Equal(line[5], account.HomeDirectory);
		Assert.Equal(line[6], account.Shell);
		Assert.Equal(line[3], account.Groups[0].Id);
		Assert.Equal("root", account.Groups[0].Name);
		Assert.Equal(account.Groups.Count, account.Groups.Select(static group => group.Id).Distinct().Count());
	}

	/// <summary>TC-ACCOUNTS-006: the account of this process resolves with the groups the system gives it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-006")]
	public async Task AccountProvider_CurrentAccount_HasItsGroups()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");
		string id = (await File.ReadAllLinesAsync("/proc/self/status", Token))
			.First(static entry => entry.StartsWith("Uid:", StringComparison.Ordinal))
			.Split('\t')[1];
		string[][] groups = [.. (await File.ReadAllLinesAsync("/etc/group", Token)).Select(static entry => entry.Split(':'))];

		SshAccount? account = await Provider().FindAsync(Environment.UserName, Token);

		Assert.NotNull(account);
		Assert.Equal(id, account.Id);
		Assert.All(
			groups.Where(entry => entry[3].Split(',').Contains(account.Name)),
			entry => Assert.Contains(new SshAccountGroup(entry[2], entry[0]), account.Groups));
	}

	/// <summary>TC-ACCOUNTS-007: a name without an account is no account.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-007")]
	public async Task AccountProvider_UnknownName_IsNoAccount()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");

		Assert.Null(await Provider().FindAsync("goldbull-no-such-account", Token));
		// A name that only looks like a number is not looked up as a user id.
		Assert.Null(await Provider().FindAsync("0", Token));
	}

	/// <summary>TC-ACCOUNTS-008: an account with user id 0 logs in only when it is named, and by a key or Kerberos.</summary>
	/// <param name="named">Whether the settings name it.</param>
	/// <param name="methods">The methods that passed, separated by commas.</param>
	/// <param name="allowed">Whether it may log in.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[Trait("Case", "TC-ACCOUNTS-008")]
	[InlineData(false, "publickey", false)]
	[InlineData(true, "publickey", true)]
	[InlineData(true, "gssapi-with-mic", true)]
	[InlineData(true, "gssapi-keyex", true)]
	[InlineData(true, "password", false)]
	[InlineData(true, "keyboard-interactive", false)]
	[InlineData(true, "hostbased", false)]
	[InlineData(true, "none", false)]
	[InlineData(true, "publickey,password", false)]
	[InlineData(true, "", false)]
	public async Task AccountProvider_PrivilegedAccount_NeedsNameAndKey(bool named, string methods, bool allowed)
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");
		ArgumentNullException.ThrowIfNull(methods);
		SshLinuxAccountProvider provider = named ? Provider("root") : Provider("Root", "toor");
		SshAccount? root = await provider.FindAsync("root", Token);

		Assert.Equal(allowed, provider.AllowsLogin(root!, methods.Split(',', StringSplitOptions.RemoveEmptyEntries)));
	}

	/// <summary>TC-ACCOUNTS-009: an unprivileged account is not held to the rule of user id 0.</summary>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-009")]
	public void AccountProvider_UnprivilegedAccount_MayUseAnyMethod()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");
		SshAccount account = new() { Name = "alice", Id = "1000", HomeDirectory = "/nonexistent", Shell = "/bin/sh", Groups = [new("1000", "alice")] };

		Assert.True(Provider().AllowsLogin(account, ["password"]));
	}

	/// <summary>TC-ACCOUNTS-010: the verb registers the provider of the system.</summary>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-010")]
	public void AccountProvider_Verb_RegistersIt()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");
		Microsoft.Extensions.DependencyInjection.ServiceCollection services = new();
		_ = Features.SshServerServiceCollectionExtensions.AddSshServer(services).UseOperatingSystemAccounts("test");
		using Microsoft.Extensions.DependencyInjection.ServiceProvider provider =
			Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services);

		Assert.IsType<SshLinuxAccountProvider>(provider.GetService(typeof(ISshAccountProvider)));
	}
}
