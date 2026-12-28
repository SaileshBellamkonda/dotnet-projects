// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Resume;
using GoldBull.Ssh.Resume.Server;
using GoldBull.Ssh.Server.Accounts.Root;
using GoldBull.Ssh.Server.Features;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>A held shell of a Windows login outlives its connection in the process of the account.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(WindowsTests.PROGRAM_FOLDER)]
public sealed class WindowsResumeTests
{
	private const int LINES = 20000;

	// The same command processor, with its variables, goes on after a lost connection, and no line is lost or doubled.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-197")]
	[SupportedOSPlatform("windows")]
	public async Task Resume_HeldShell_IsAttachedWithItsState()
	{
		WindowsTests.SkipUnlessSystem();
		CancellationToken token = TestContext.Current.CancellationToken;
		using TestAccount account = TestAccount.Create();
		await using LoginServer server = await LoginServer.StartAsync(
			more: static builder =>
			{
				_ = builder.UseTerminalHandler("test");
				_ = builder.AddSessionResumeServer("test", static options => options.HeldSessionLifetime = TimeSpan.FromMinutes(5));
			},
			childOptions: ["--resume"]);
		await using ISshResumableSession session = await server.ExplainedAsync(() => server.ResumableShellAsync(account.Name, account.Password));
		using StreamReader output = new(session.Stream, Encoding.UTF8, leaveOpen: true);

		await SendAsync(session, $"@echo off\r\nset kept=before\r\nfor /L %i in (1,1,{LINES}) do @echo n%i\r\n");
		await UntilLineAsync(server, output, "n1");
		int[] shells = WindowsTests.ProcessesOf(account.Name, "cmd.exe");

		// In the middle of the output, so that what was on its way has to be sent again.
		server.Cut();
		_ = await server.ExplainedAsync(async () =>
		{
			await session.ResumeAsync(token);

			return true;
		});
		// One line, so that what of the input shows in the output is none of the lines waited for.
		await SendAsync(session, "echo state %kept%&whoami\r\n");

		for (int expected = 2; expected <= LINES; expected++)
		{
			Assert.Equal($"n{expected}", await LineAsync(output));
		}

		await UntilLineAsync(server, output, "state before");
		await UntilAsync(
			server,
			output,
			line => line.EndsWith("\\" + account.Name, StringComparison.OrdinalIgnoreCase),
			"the account");
		Assert.Equal(Assert.Single(shells), Assert.Single(WindowsTests.ProcessesOf(account.Name, "cmd.exe")));
	}

	private static async Task SendAsync(ISshResumableSession session, string lines)
	{
		await session.Stream.WriteAsync(Encoding.UTF8.GetBytes(lines), TestContext.Current.CancellationToken);
		await session.Stream.FlushAsync(TestContext.Current.CancellationToken);
	}

	private static async Task<string> LineAsync(StreamReader output) =>
		(await output.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(60)))?.TrimEnd()
			?? throw new InvalidOperationException("The shell ended early.");

	// What the command processor says before the echo is off comes first.
	private static Task UntilLineAsync(LoginServer server, StreamReader output, string wanted) =>
		UntilAsync(server, output, line => line == wanted, wanted);

	private static async Task UntilAsync(LoginServer server, StreamReader output, Func<string, bool> wanted, string what)
	{
		List<string> before = [];

		while (before.Count < 50)
		{
			string line = await LineAsync(output);

			if (wanted(line))
			{
				return;
			}

			before.Add(line);
		}

		Assert.Fail($"No line of {what}, but: {string.Join(" | ", before)} Server log: {string.Join(" | ", server.Log)}");
	}
}
