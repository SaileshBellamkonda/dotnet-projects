// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>Shells and commands of logged-in accounts.</summary>
/// <remarks>Specification: RFC 4254 sections 6.2, 6.5, 6.9 and 6.10.</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(nameof(KeyHomes))]
public sealed class ShellExecTests
{
	private static readonly SshSessionRequest TERMINAL = new()
	{
		Terminal = new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(80, 24, 0, 0) },
	};

	/// <summary>TC-ACCOUNTS-082: a command runs in the account's shell, with both outputs and the status.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-082")]
	public async Task ShellExec_Command_RunsAsTheAccount()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);

		await using ISshRemoteProgram program =
			await UserSessions.StartCommandAsync(connection, "id -un; echo \"$0\"; pwd; echo wrong >&2; exit 7");
		(string output, string errors, SshSessionExit exit) = await UserSessions.FinishAsync(program);

		Assert.Equal($"{PamSessions.USER}\n/bin/sh\n{KeyHomes.Home(PamSessions.USER)}\n", output);
		Assert.Equal("wrong\n", errors);
		Assert.Equal(7u, exit.ExitStatus);
	}

	/// <summary>TC-ACCOUNTS-083: a shell reads what is typed on the account's terminal.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-083")]
	public async Task ShellExec_Shell_RunsOnATerminal()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: TestContext.Current.CancellationToken);

		await using ISshRemoteProgram shell =
			await new SshSessionClient().StartShellAsync(channel, TERMINAL, TestContext.Current.CancellationToken);
		(string output, _, SshSessionExit exit) = await UserSessions.FinishAsync(shell, "echo who=$(id -un) size=$(stty size); exit 3\n");

		Assert.Contains($"who={PamSessions.USER} size=24 80", output, StringComparison.Ordinal);
		Assert.Equal(3u, exit.ExitStatus);
	}

	/// <summary>TC-ACCOUNTS-084: the terminal of a command belongs to the account.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-084")]
	public async Task ShellExec_CommandWithATerminal_OwnsIt()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);

		string output = await UserSessions.OutputAsync(connection, "stat -c %U \"$(tty)\"", TERMINAL);

		Assert.Equal(PamSessions.USER, output.Trim());
	}

	/// <summary>TC-ACCOUNTS-085: much more than may be on its way arrives whole in both directions.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-085")]
	public async Task ShellExec_MuchData_ArrivesWhole()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);
		string sent = new('x', 4 * 1024 * 1024);

		await using ISshRemoteProgram program = await UserSessions.StartCommandAsync(connection, "cat");
		(string output, _, SshSessionExit exit) = await UserSessions.FinishAsync(program, sent);

		Assert.Equal(sent.Length, output.Length);
		Assert.Equal(sent, output);
		Assert.Equal(0u, exit.ExitStatus);
	}

	/// <summary>TC-ACCOUNTS-086: a signal of the client reaches the program.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-086")]
	public async Task ShellExec_Signal_EndsTheProgram()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);

		await using ISshRemoteProgram program = await UserSessions.StartCommandAsync(connection, "echo ready; exec sleep 60");
		byte[] ready = new byte[6];
		await program.Channel.Stream.ReadExactlyAsync(ready, TestContext.Current.CancellationToken);
		await program.SignalAsync(SshSignalNames.TERMINATE, TestContext.Current.CancellationToken);
		SshSessionExit exit = await program.Completion.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

		Assert.Equal(SshSignalNames.TERMINATE, exit.SignalName);
	}

	/// <summary>TC-ACCOUNTS-087: two accounts at once run as themselves.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-087")]
	public async Task ShellExec_TwoAccounts_RunAsThemselves()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection first = await UserSessions.LoginAsync(server);
		ISshConnection second = await UserSessions.LoginAsync(server, PamSessions.STOPPED);

		string[] names = await Task.WhenAll(
			UserSessions.OutputAsync(first, "sleep 1; id -un"),
			UserSessions.OutputAsync(second, "sleep 1; id -un"),
			UserSessions.OutputAsync(first, "id -un"));

		Assert.Equal([PamSessions.USER + "\n", PamSessions.STOPPED + "\n", PamSessions.USER + "\n"], names);
	}

	/// <summary>TC-ACCOUNTS-088: an account without its home folder starts in the root folder.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-088")]
	public async Task ShellExec_NoHome_StartsInTheRootFolder()
	{
		KeyHomes.SkipUnlessContainer();
		string home = KeyHomes.Home(PamSessions.USER);

		if (Directory.Exists(home))
		{
			Directory.Delete(home, recursive: true);
		}

		try
		{
			await using LoginServer server = await UserSessions.StartAsync();
			ISshConnection connection = await UserSessions.LoginAsync(server);

			Assert.Equal("/\n", await UserSessions.OutputAsync(connection, "pwd"));
		}
		finally
		{
			KeyHomes.Reset(PamSessions.USER);
		}
	}

	/// <summary>TC-ACCOUNTS-089: the shell of an account that refuses logins is what runs, and it refuses.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-089")]
	public async Task ShellExec_NoLoginShell_RunsNothing()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server, PamSessions.CLOSED_SHELL);

		await using ISshRemoteProgram program = await UserSessions.StartCommandAsync(connection, "id");
		(string output, _, SshSessionExit exit) = await UserSessions.FinishAsync(program);

		Assert.DoesNotContain("uid=", output, StringComparison.Ordinal);
		Assert.Equal(1u, exit.ExitStatus);
	}

	/// <summary>TC-ACCOUNTS-091: a handler that would work as the server stops the start.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-091")]
	public async Task ShellExec_WorkAsTheServer_StopsTheStart()
	{
		KeyHomes.SkipUnlessContainer();

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(
			() => LoginServer.StartAsync(more: static builder => builder.ConfigureChannels(static channels => channels.AddSubsystem("test", new Own()))));

		Assert.Contains("not as the user", refused.Message, StringComparison.Ordinal);
	}

	private sealed class Own : ISshSubsystem
	{
		public string Name => "own";

		public ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}
}
