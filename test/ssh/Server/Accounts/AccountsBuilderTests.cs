// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>The verb of operating system accounts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AccountsBuilderTests
{
	/// <summary>TC-ACCOUNTS-001: a server with operating system accounts does not start while it would run work as itself.</summary>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-001")]
	public void UseOperatingSystemAccounts_Server_DoesNotStart()
	{
		ServiceCollection services = new();
		_ = services.AddSshServer().UseOperatingSystemAccounts("test");
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException refused = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IOptionsMonitor<SshServerOptions>>().Get(Options.DefaultName));

		Assert.Contains(refused.Failures, failure => failure.Contains("cannot run programs as the user", StringComparison.Ordinal));
	}

	/// <summary>TC-ACCOUNTS-002: the settings given to the verb are the ones of that server.</summary>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-002")]
	public void UseOperatingSystemAccounts_NamedServer_KeepsItsOwnSettings()
	{
		ServiceCollection services = new();
		_ = services.AddSshServer("one").UseOperatingSystemAccounts("test", options => options.PrivilegedAccounts.Add("root"));
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<SshOperatingSystemAccountOptions> options = provider.GetRequiredService<IOptionsMonitor<SshOperatingSystemAccountOptions>>();

		Assert.Equal(["root"], options.Get("one").PrivilegedAccounts);
		Assert.Empty(options.Get(Options.DefaultName).PrivilegedAccounts);
		Assert.Equal("goldbull-ssh", options.Get("one").ServiceAccount);
	}

	/// <summary>TC-ACCOUNTS-045: a start says when the service account does not exist or is privileged.</summary>
	/// <param name="account">The service account of the settings.</param>
	/// <param name="named">Whether the start names it as unusable.</param>
	[Theory]
	[Trait("Case", "TC-ACCOUNTS-045")]
	[InlineData("goldbull-no-such-account", true)]
	[InlineData("root", true)]
	[InlineData("daemon", false)]
	public void UseOperatingSystemAccounts_ServiceAccount_IsChecked(string account, bool named)
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Needs Linux.");
		ServiceCollection services = new();
		_ = services.AddSshServer().UseOperatingSystemAccounts("test", options => options.ServiceAccount = account);
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException refused = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IOptionsMonitor<SshServerOptions>>().Get(Options.DefaultName));

		Assert.Equal(named, refused.Failures.Any(failure => failure.Contains("service account", StringComparison.Ordinal)));
	}
}
