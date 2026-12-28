// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>The smoke host, compiled ahead of time, logs an account in through every process of its server.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
[Collection(nameof(KeyHomes))]
public sealed class AotLoginTests
{
	/// <summary>TC-ACCOUNTS-113: a server compiled ahead of time runs <c>id</c> as the account that logged in.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-113")]
	public async Task AotLogin_Account_RunsAsItself()
	{
		KeyHomes.SkipUnlessContainer();
		string smoke = Path.Combine(AppContext.BaseDirectory, "probe-aot", "GoldBull.Ssh.AotSmoke");
		ProcessStartInfo start = new(smoke, ["account-login", PamSessions.USER, PamSessions.PASSWORD])
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		using Process process = Process.Start(start)!;
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(90));

		try
		{
			Task<string> said = process.StandardOutput.ReadToEndAsync(limit.Token);
			Task<string> complained = process.StandardError.ReadToEndAsync(limit.Token);
			await process.WaitForExitAsync(limit.Token);

			Assert.True(process.ExitCode == 0, await complained);
			string id = await said;
			Assert.Contains($"({PamSessions.USER}) gid=", id, StringComparison.Ordinal);
			Assert.StartsWith("uid=", id, StringComparison.Ordinal);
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
