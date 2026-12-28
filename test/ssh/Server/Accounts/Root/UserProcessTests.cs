// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>The process of a logged-in account: what it is and what becomes of the connection without it.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(nameof(KeyHomes))]
public sealed class UserProcessTests
{
	private const string SERVICE = "/etc/pam.d/goldbull-ssh";

	/// <summary>TC-ACCOUNTS-080: a command has the ids, groups and mask of its account and no capability.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-080")]
	public async Task UserProcess_Identity_IsTheAccounts()
	{
		KeyHomes.SkipUnlessContainer();
		string service = await File.ReadAllTextAsync(SERVICE, TestContext.Current.CancellationToken);
		// A group a PAM module gives and a mask of its own, which a server that looked at the account database would miss.
		await File.WriteAllTextAsync(SERVICE, service + "session required pam_umask.so umask=0027 nousergroups\n", TestContext.Current.CancellationToken);

		try
		{
			await using LoginServer server = await UserSessions.StartAsync();
			ISshConnection connection = await UserSessions.LoginAsync(server);

			string output = await UserSessions.OutputAsync(
				connection, "id -u; id -g; id -G; umask; grep -E '^Cap(Prm|Eff|Amb)' /proc/self/status");

			string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
			Assert.Equal(Run("id", "-u", PamSessions.USER), lines[0]);
			Assert.Equal(Run("id", "-g", PamSessions.USER), lines[1]);
			Assert.Equal(Sorted(Run("id", "-G", PamSessions.USER)), Sorted(lines[2]));
			Assert.Equal("0027", lines[3]);
			Assert.All(lines[4..], static line => Assert.EndsWith("0000000000000000", line, StringComparison.Ordinal));
		}
		finally
		{
			await File.WriteAllTextAsync(SERVICE, service, CancellationToken.None);
		}
	}

	/// <summary>TC-ACCOUNTS-081: the parent of a command is the account's and cannot be looked into.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-081")]
	public async Task UserProcess_Itself_IsNotDumpable()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);

		// "exec" leaves no shell between: the parent of stat is the process of the account.
		string output = await UserSessions.OutputAsync(
			connection, "grep '^Uid' /proc/$PPID/status; stat -c %u /proc/$PPID/environ; cat /proc/$PPID/environ 2>/dev/null || echo closed");

		string id = Run("id", "-u", PamSessions.USER);
		string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
		Assert.Equal(["Uid:", id, id, id, id], lines[0].Split('\t'));
		// The files of a process that is not dumpable are root's (prctl(2)).
		Assert.Equal("0", lines[1]);
		Assert.Equal("closed", lines[2]);
	}

	/// <summary>TC-ACCOUNTS-090: a connection whose process of the account is gone ends.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-090")]
	public async Task UserProcess_Killed_EndsTheConnection()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);

		await using Client.Sessions.ISshRemoteProgram program =
			await UserSessions.StartCommandAsync(connection, "echo ready; sleep 1; kill -9 $PPID; sleep 30");
		byte[] ready = new byte[6];
		await program.Channel.Stream.ReadExactlyAsync(ready, TestContext.Current.CancellationToken);

		await connection.Closed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
	}

	private static string Sorted(string ids) => string.Join(' ', ids.Split(' ').Order(StringComparer.Ordinal));

	private static string Run(string program, params string[] arguments)
	{
		using System.Diagnostics.Process process = System.Diagnostics.Process.Start(
			new System.Diagnostics.ProcessStartInfo(program, arguments) { RedirectStandardOutput = true })!;
		string output = process.StandardOutput.ReadToEnd();
		process.WaitForExit();

		return output.Trim();
	}
}
