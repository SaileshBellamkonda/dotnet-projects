// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Terminal;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>What becomes of the processes and sessions of a connection, and what a server with accounts refuses.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(nameof(KeyHomes))]
public sealed partial class LifecycleTests
{
	private const string SERVICE = "/etc/pam.d/goldbull-ssh";

	// Ignores the hang-up, so that only a kill ends it, and names itself, its parent and that one's parent.
	private const string LASTING = "sh -c 'trap \"\" HUP TERM; exec sleep 300' >/dev/null 2>&1 & "
		+ "echo $! $PPID $(grep ^PPid /proc/$PPID/status | cut -f2)";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-ACCOUNTS-096: a server with accounts whose separation is turned off afterwards does not start.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-096")]
	public async Task Start_SeparationTurnedOff_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(() => LoginServer.StartAsync(
			more: static builder => builder.UseTerminalHandler("test").Services
				.PostConfigure<SshServerSeparationOptions>(static options => options.Enabled = false)));

		Assert.Contains("has to be separated", refused.Message, StringComparison.Ordinal);
	}

	/// <summary>TC-ACCOUNTS-102: what the network process registers itself is held to the same rule.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-102")]
	public async Task Start_UnscopedInTheNetworkProcess_IsRefused()
	{
		KeyHomes.SkipUnlessContainer();
		static void Own(ISshServerBuilder builder) =>
			builder.ConfigureChannels(static channels => channels.AddSubsystem("test", new ScopedOwn()));

		// The same registration, user-scoped there, starts: the names agree and nothing else differs.
		await using (await LoginServer.StartAsync(more: Own, childOptions: ["--scoped-subsystem"]))
		{
		}

		await Assert.ThrowsAsync<InvalidOperationException>(() => LoginServer.StartAsync(more: Own, childOptions: ["--own-subsystem"]));
	}

	/// <summary>TC-ACCOUNTS-101: a session starts with the mask 022, whatever the server runs with.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-101")]
	public async Task Session_ServerWithAnOpenMask_StartsWith022()
	{
		KeyHomes.SkipUnlessContainer();
		string service = await File.ReadAllTextAsync(SERVICE, Token);
		// Without the session modules of the system, among them the one that sets a mask.
		await File.WriteAllTextAsync(SERVICE, service.Replace("@include common-session", "session required pam_permit.so", StringComparison.Ordinal), Token);
		uint before = SetMask(0);

		try
		{
			await using LoginServer server = await UserSessions.StartAsync();
			ISshConnection connection = await UserSessions.LoginAsync(server);

			Assert.Equal("0022\n", await UserSessions.OutputAsync(connection, "umask"));
		}
		finally
		{
			_ = SetMask(before);
			await File.WriteAllTextAsync(SERVICE, service, CancellationToken.None);
		}
	}

	/// <summary>TC-ACCOUNTS-103: a killed process of an account leaves no program and no zombie.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-103")]
	public async Task Lifecycle_ProcessOfTheAccountKilled_LeavesNothing()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);
		(ISshRemoteProgram program, int[] ids) = await StartAsync(connection, LASTING + "; sleep 2; kill -9 $PPID; sleep 300");

		await using (program)
		{
			await connection.Closed.WaitAsync(TimeSpan.FromSeconds(60), Token);
			await GoneAsync(ids);
		}
	}

	/// <summary>TC-ACCOUNTS-104: a closed connection leaves no process of its own.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-104")]
	public async Task Lifecycle_ConnectionClosed_LeavesNothing()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);
		(ISshRemoteProgram program, int[] ids) = await StartAsync(connection, LASTING + "; sleep 300");
		PamSessions.Clear();

		await program.DisposeAsync();
		await connection.DisposeAsync();

		// The command's own session is ended, so also what it put in the background.
		await GoneAsync(ids);
		await ClosedSessionAsync();
	}

	/// <summary>TC-ACCOUNTS-105: a connection whose PAM helper is killed ends, and its processes with it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-105")]
	public async Task Lifecycle_HelperKilled_EndsTheRest()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);
		(ISshRemoteProgram program, int[] ids) = await StartAsync(connection, "sleep 300 >/dev/null 2>&1 & echo $! $PPID $(grep ^PPid /proc/$PPID/status | cut -f2); wait");

		await using (program)
		{
			KeyHomes.Run("kill", "-9", ids[2].ToString(CultureInfo.InvariantCulture));

			await connection.Closed.WaitAsync(TimeSpan.FromSeconds(60), Token);
			await GoneAsync(ids);
		}
	}

	/// <summary>TC-ACCOUNTS-106: a connection whose network process is killed ends, and its processes with it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-106")]
	public async Task Lifecycle_NetworkProcessKilled_EndsTheRest()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);
		(ISshRemoteProgram program, int[] ids) = await StartAsync(connection, LASTING + "; sleep 300");
		PamSessions.Clear();

		await using (program)
		{
			foreach (string path in Directory.GetDirectories("/proc"))
			{
				if (int.TryParse(Path.GetFileName(path), NumberStyles.None, CultureInfo.InvariantCulture, out int process)
					&& await CommandLineAsync(path) is { } line && line.Contains("\0serve-accounts\0", StringComparison.Ordinal))
				{
					KeyHomes.Run("kill", "-9", process.ToString(CultureInfo.InvariantCulture));
				}
			}

			await connection.Closed.WaitAsync(TimeSpan.FromSeconds(60), Token);
			await GoneAsync(ids);
			await ClosedSessionAsync();
		}
	}

	/// <summary>TC-ACCOUNTS-097: a stopped process of an account costs its connection, and nothing is left.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-097")]
	public async Task Lifecycle_ProcessOfTheAccountStopped_EndsTheConnection()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);
		List<ISshRemoteProgram> programs = [];
		List<int> ids = [];

		for (int i = 0; i < 6; i++)
		{
			(ISshRemoteProgram program, int[] one) = await StartAsync(connection, "echo $$ $PPID; exec cat >/dev/null");
			programs.Add(program);
			ids.AddRange(one);
		}

		(ISshRemoteProgram stopper, _) = await StartAsync(connection, "echo $$; sleep 1; kill -STOP $PPID; exec sleep 300");
		programs.Add(stopper);
		await Task.Delay(TimeSpan.FromSeconds(2), Token);
		byte[] input = new byte[512 * 1024];

		// More than the channels to the stopped process hold, so that the server's writes wait.
		Task[] writing = [.. programs.Take(6).Select(program => program.Channel.Stream.WriteAsync(input, Token).AsTask())];

		await connection.Closed.WaitAsync(TimeSpan.FromSeconds(90), Token);
		await GoneAsync([.. ids.Distinct()]);
		_ = await Task.WhenAny(Task.WhenAll(writing));

		foreach (ISshRemoteProgram program in programs)
		{
			await program.DisposeAsync();
		}
	}

	/// <summary>TC-ACCOUNTS-107: an account is logged in on only so many connections at once.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-107")]
	public async Task Lifecycle_ConnectionsOfAnAccount_AreLimited()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await LoginServer.StartAsync(static options => options.MaximumConnectionsPerAccount = 1);
		IAsyncDisposable first = await server.PasswordAsync(PamSessions.USER, PamSessions.PASSWORD);

		await Assert.ThrowsAnyAsync<SshException>(() => server.PasswordAsync(PamSessions.USER, PamSessions.PASSWORD));
		// Another account has its own count.
		_ = await server.PasswordAsync(PamSessions.STOPPED, PamSessions.PASSWORD);
		await first.DisposeAsync();

		// The place is given back when the server has ended the first connection.
		for (int attempt = 0; ; attempt++)
		{
			try
			{
				_ = await server.PasswordAsync(PamSessions.USER, PamSessions.PASSWORD);

				break;
			}
			catch (SshException) when (attempt < 10)
			{
				await Task.Delay(TimeSpan.FromSeconds(1), Token);
			}
		}

		Assert.Contains("The account is logged in as often as it may be.", server.Refusals());
	}

	/// <summary>TC-ACCOUNTS-108: after a killed process, a program that another real user runs is left.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-108")]
	public async Task Lifecycle_ProgramOfAnotherUser_IsLeft()
	{
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);
		PamSessions.Clear();
		// The first becomes user 0 as a program run through sudo does.
		(ISshRemoteProgram program, int[] ids) = await StartAsync(
			connection,
			"/usr/local/bin/goldbull-as-root --reuid=0 sleep 300 >/dev/null 2>&1 & root=$!; sleep 300 >/dev/null 2>&1 & "
				+ "echo $root $!; sleep 2; kill -9 $PPID; sleep 300");

		try
		{
			await using (program)
			{
				await connection.Closed.WaitAsync(TimeSpan.FromSeconds(60), Token);
				// The session closes after what was left behind is ended.
				await ClosedSessionAsync();
				await GoneAsync([ids[1]]);
				Assert.Contains("\nUid:\t0\t", await File.ReadAllTextAsync($"/proc/{ids[0]}/status", Token), StringComparison.Ordinal);
			}
		}
		finally
		{
			KeyHomes.Run("kill", "-9", ids[0].ToString(CultureInfo.InvariantCulture));
		}
	}

	/// <summary>TC-ACCOUNTS-114: after a killed process, a long chain of processes started by one another is ended.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-114")]
	public async Task Lifecycle_LongChainOfProcesses_IsEnded()
	{
		const string MARK = "goldbull-chain";
		KeyHomes.SkipUnlessContainer();
		await using LoginServer server = await UserSessions.StartAsync();
		ISshConnection connection = await UserSessions.LoginAsync(server);
		PamSessions.Clear();
		// Each shell of the chain waits for the next; the last one kills the process of the account.
		(ISshRemoteProgram program, _) = await StartAsync(
			connection,
			"sh -c 'n() { if [ $1 -gt 0 ]; then (n $(($1-1)) $2); :; else echo $$; sleep 1; kill -9 $2; exec sleep 300; fi; }; n 600 $1' "
				+ MARK + " $PPID");

		await using (program)
		{
			await connection.Closed.WaitAsync(TimeSpan.FromSeconds(60), Token);
			await ClosedSessionAsync();
			List<string> left = [];

			foreach (string path in Directory.GetDirectories("/proc"))
			{
				if (int.TryParse(Path.GetFileName(path), NumberStyles.None, CultureInfo.InvariantCulture, out _)
					&& await CommandLineAsync(path) is { } line && line.Contains(MARK, StringComparison.Ordinal))
				{
					left.Add(path);
				}
			}

			Assert.Empty(left);
		}
	}

	// Starts a command whose first line is process ids.
	private static async Task<(ISshRemoteProgram Program, int[] Ids)> StartAsync(ISshConnection connection, string command)
	{
		ISshRemoteProgram program = await UserSessions.StartCommandAsync(connection, command);
		StringBuilder line = new();
		byte[] one = new byte[1];

		while (true)
		{
			await program.Channel.Stream.ReadExactlyAsync(one, Token).AsTask().WaitAsync(TimeSpan.FromSeconds(30), Token);

			if (one[0] == (byte)'\n')
			{
				break;
			}

			_ = line.Append((char)one[0]);
		}

		return (program, [.. line.ToString().Split(' ').Select(static id => int.Parse(id, CultureInfo.InvariantCulture))]);
	}

	private static async Task<string?> CommandLineAsync(string process)
	{
		try
		{
			return await File.ReadAllTextAsync(Path.Combine(process, "cmdline"), Token);
		}
		catch (IOException)
		{
			return null;
		}
	}

	// Neither running nor a zombie.
	private static async Task GoneAsync(IReadOnlyList<int> ids)
	{
		long started = TimeProvider.System.GetTimestamp();
		int[] left;

		while ((left = [.. ids.Where(static id => Directory.Exists("/proc/" + id.ToString(CultureInfo.InvariantCulture)))]).Length > 0
			&& TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromSeconds(60))
		{
			await Task.Delay(100, Token);
		}

		Assert.Empty(left);
	}

	private static async Task ClosedSessionAsync()
	{
		long started = TimeProvider.System.GetTimestamp();

		while (!PamSessions.Lines().Contains("close_session " + PamSessions.USER)
			&& TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromSeconds(60))
		{
			await Task.Delay(100, Token);
		}

		Assert.Contains("close_session " + PamSessions.USER, PamSessions.Lines());
	}

	[LibraryImport("libc", EntryPoint = "umask")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial uint SetMask(uint mask);

	private sealed class ScopedOwn : ISshSubsystem, ISshUserScoped
	{
		public string Name => "own";

		public ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}
}
