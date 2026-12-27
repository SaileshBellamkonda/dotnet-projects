// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Accounts.Root;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Tests of shells and commands of a Windows login.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(WindowsTests.PROGRAM_FOLDER)]
public sealed class WindowsShellExecTests
{
	// The exit status is the program's, and the error output is apart from the output.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-184")]
	[SupportedOSPlatform("windows")]
	public async Task Command_GivesItsOutputItsErrorsAndItsStatus()
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		await using LoginServer server = await WindowsTests.StartServerAsync();
		ISshConnection connection = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);

		await using ISshRemoteProgram program = await server.ExplainedAsync(() => UserSessions.StartCommandAsync(connection, "echo out& echo err 1>&2& exit 7"));
		(string output, string errors, SshSessionExit exit) = await UserSessions.FinishAsync(program);

		Assert.Equal("out", output.Trim());
		Assert.Equal("err", errors.Trim());
		Assert.Equal(7u, exit.ExitStatus);
	}

	// A shell, with a pseudo-console and without one, reads what the client types and runs it as the account.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-185")]
	[SupportedOSPlatform("windows")]
	public async Task Shell_RunsWhatIsTypedAsTheAccount(bool terminal)
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		await using LoginServer server = await WindowsTests.StartServerAsync();
		ISshConnection connection = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);
		SshSessionRequest? request = terminal
			? new SshSessionRequest { Terminal = new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(120, 40, 0, 0) } }
			: null;
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: TestContext.Current.CancellationToken);

		await using ISshRemoteProgram shell =
			await server.ExplainedAsync(
			async () => await new SshSessionClient().StartShellAsync(channel, request, TestContext.Current.CancellationToken));
		(string output, _, SshSessionExit exit) = await UserSessions.FinishAsync(shell, "whoami\r\nexit\r\n");

		Assert.Contains("\\" + account.Name, output, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(0u, exit.ExitStatus);
	}

	// What only the system may open stays closed to the program of the login.
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-ACCOUNTS-186")]
	[SupportedOSPlatform("windows")]
	public async Task Command_CannotOpenWhatTheAccountMayNot()
	{
		WindowsTests.SkipUnlessSystem();
		using TestAccount account = TestAccount.Create();
		await using LoginServer server = await WindowsTests.StartServerAsync();
		ISshConnection connection = (ISshConnection)await server.PasswordAsync(account.Name, account.Password);
		string closed = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "gbssh-closed-" + Guid.NewGuid().ToString("N"));
		await File.WriteAllTextAsync(closed, "secret-of-the-system", TestContext.Current.CancellationToken);

		try
		{
			WindowsTests.Run("icacls.exe", closed, "/inheritance:r", "/grant", "*S-1-5-18:F");

			await using ISshRemoteProgram program = await server.ExplainedAsync(() => UserSessions.StartCommandAsync(connection, "type " + closed));
			(string output, _, SshSessionExit exit) = await UserSessions.FinishAsync(program);

			Assert.DoesNotContain("secret-of-the-system", output, StringComparison.Ordinal);
			Assert.NotEqual(0u, exit.ExitStatus);
		}
		finally
		{
			File.Delete(closed);
		}
	}
}
