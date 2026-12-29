// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>The smoke host, compiled ahead of time, logs a Windows account in through every process of its server.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(WindowsTests.PROGRAM_FOLDER)]
public sealed class WindowsAotLoginTests
{
	// A server compiled ahead of time runs a command as the account that logged in, its child processes compiled so too.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-190")]
	[SupportedOSPlatform("windows")]
	public async Task AotLogin_Account_RunsAsItself()
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		string smoke = Path.Combine(AppContext.BaseDirectory, "probe-aot", "GoldBull.Ssh.AotSmoke.exe");
		ProcessStartInfo start = new(smoke, ["account-login", account.Name, account.Password])
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		using Process process = Process.Start(start)!;
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(120));

		try
		{
			Task<string> said = process.StandardOutput.ReadToEndAsync(limit.Token);
			Task<string> complained = process.StandardError.ReadToEndAsync(limit.Token);
			await process.WaitForExitAsync(limit.Token);

			Assert.True(process.ExitCode == 0, await complained);
			Assert.EndsWith("\\" + account.Name, (await said).Trim(), StringComparison.OrdinalIgnoreCase);
		}
		finally
		{
			if (!process.HasExited)
			{
				process.Kill(entireProcessTree: true);
			}
		}
	}
}
