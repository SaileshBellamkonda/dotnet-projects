// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>In a PAM helper: starts the process of the account as its child and carries the channel to it.</summary>
/// <remarks>
/// <para>
/// The child inherits what the modules set for the session of this process: limits (pam_limits), the file mode mask
/// (pam_umask) and the login id. It is told to take the user id of the admitted account and the groups this process
/// holds, those of initgroups(3) and of pam_setcred(3) (getgroups(2)), and proves both before it does anything. What it
/// and the server tell each other is copied, not read.
/// </para>
/// <para>
/// The helper takes over the processes that lose their parent below it (prctl(2), PR_SET_CHILD_SUBREAPER) and reaps the
/// ones that end. When the process of the account did not end by itself in good order, killed or stopped, the programs it
/// could not end are killed here: those whose real user is the account. One that runs as another real user, such as a
/// daemon that was started through sudo, is left to run, as is what a handler left running on purpose.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal static partial class SshLinuxUserProcess
{
	// linux/prctl.h, bits/waitflags.h and asm-generic/signal.h.
	private const int PR_SET_CHILD_SUBREAPER = 36;
	private const int WNOHANG = 1;
	private const int SIGKILL = 9;

	private static readonly TimeSpan ReapPause = TimeSpan.FromSeconds(2);

	// Both sides read without waiting for anything, so one that takes no bytes for this long is stopped or hostile.
	private static readonly TimeSpan WriteTime = TimeSpan.FromSeconds(10);

	// What the process has to end its programs once its channel closed, and then to end once it is killed.
	private static readonly TimeSpan EndTime = TimeSpan.FromSeconds(15);
	private static readonly TimeSpan KillTime = TimeSpan.FromSeconds(2);

	// For what the process left behind.
	private static readonly TimeSpan OrphanTime = TimeSpan.FromSeconds(3);

	/// <summary>The longest that ending takes, which the time the helper is given includes.</summary>
	public static readonly TimeSpan LongestEnd = WriteTime + EndTime + KillTime + OrphanTime;

	/// <summary>Starts the process, answers the server and carries the channel until either end is gone.</summary>
	/// <param name="launcher">What starts the process.</param>
	/// <param name="server">The channel to the server.</param>
	/// <param name="session">The open session of the admitted account.</param>
	/// <remarks>It blocks the calling thread, which is that of the session.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever fails, the server is told that there is no process.")]
	public static void Run(ISshHelperProcessLauncher launcher, Stream server, SshLinuxPamSession session)
	{
		ISshHelperProcess process;
		HashSet<int> own;
		uint user;

		try
		{
			if (ProcessControl(PR_SET_CHILD_SUBREAPER, 1, 0, 0, 0) != 0)
			{
				throw new IOException("The PAM helper cannot take over processes that lose their parent.");
			}

			// Those a module started are its own to look after.
			own = [.. Processes()[Environment.ProcessId]];

			user = uint.Parse(session.UserId!, NumberStyles.None, CultureInfo.InvariantCulture);
			process = launcher
				.StartAsync(SshAccountProcess.ROLE, new SshHelperIdentity(user, Groups(session.Group)), serverName: null)
				.AsTask()
				.GetAwaiter()
				.GetResult();
		}
		catch (Exception)
		{
			SshPamMessages.WriteReply(server, new(SshPamMessages.Outcome.Refused, 0));

			return;
		}

		try
		{
			SshPamMessages.WriteReply(server, new(SshPamMessages.Outcome.Allowed, 0));
			SshPamMessages.WriteVariables(server, session.Environment());
			using Timer reaper = new(_ => Reap(own, process.ProcessId), state: null, ReapPause, ReapPause);
			CarryAsync(server, process.Channel, WriteTime).GetAwaiter().GetResult();
		}
		finally
		{
			// Closes the channel, at which the process ends its programs.
			process.DisposeAsync().AsTask().GetAwaiter().GetResult();

			if (!process.Exited.Wait(EndTime))
			{
				process.Kill();
				_ = process.Exited.Wait(KillTime);
			}

			// Only a process that returned from its work ended its programs; one that was killed did not.
			if (process.Exited is not Task<int> { IsCompletedSuccessfully: true, Result: 0 })
			{
				EndOrphans(own, user);
			}
		}
	}

	/// <summary>Copies both ways until either side closes its end or takes no more.</summary>
	/// <param name="server">The channel to the server.</param>
	/// <param name="process">The channel to the process of the account.</param>
	/// <param name="writeTime">How long a side has to take what is written to it.</param>
	/// <returns>A <see cref="Task"/> that completes when nothing more is copied.</returns>
	internal static async Task CarryAsync(Stream server, Stream process, TimeSpan writeTime)
	{
		using CancellationTokenSource stop = new();
		Task down = CopyAsync(server, process, writeTime, stop.Token);
		Task up = CopyAsync(process, server, writeTime, stop.Token);
		_ = await Task.WhenAny(down, up).ConfigureAwait(false);
		await stop.CancelAsync().ConfigureAwait(false);
		await Task.WhenAll(down, up).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}

	// A write that is not taken in time ends the carrying: a stopped process would otherwise hold its helper for ever.
	private static async Task CopyAsync(Stream from, Stream to, TimeSpan writeTime, CancellationToken stop)
	{
		byte[] buffer = new byte[64 * 1024];
		int read;

		while ((read = await from.ReadAsync(buffer, stop).ConfigureAwait(false)) > 0)
		{
			using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(stop);
			bound.CancelAfter(writeTime);
			await to.WriteAsync(buffer.AsMemory(0, read), bound.Token).ConfigureAwait(false);
		}
	}

	// What lost its parent and ended since, but not the process of the account, which its starter reaps.
	private static void Reap(HashSet<int> own, int user)
	{
		foreach (int child in Processes()[Environment.ProcessId])
		{
			if (child != user && !own.Contains(child))
			{
				_ = WaitProcess(child, out _, WNOHANG);
			}
		}
	}

	// Until nothing of the account is left: a program may start another while it is being looked for. Only a child of this
	// process is signalled, which keeps its identifier until this process reaps it. Once one has ended, its children are
	// children of this process (prctl(2)), so one look at the processes walks down a whole chain. What runs as another
	// real user, as a service that was started through sudo does, is left to run, and so is what is below it.
	private static void EndOrphans(HashSet<int> own, uint account)
	{
		long started = TimeProvider.System.GetTimestamp();
		bool found = true;

		while (found && TimeProvider.System.GetElapsedTime(started) < OrphanTime)
		{
			found = false;
			ILookup<int, int> tree = Processes();
			Queue<int> next = new(tree[Environment.ProcessId].Where(child => !own.Contains(child)));

			while (next.TryDequeue(out int process) && TimeProvider.System.GetElapsedTime(started) < OrphanTime)
			{
				if (Parent(process) != Environment.ProcessId)
				{
					continue;
				}

				if (!IsRunBy(process, account))
				{
					_ = WaitProcess(process, out _, WNOHANG);
					continue;
				}

				found = true;
				_ = Kill(process, SIGKILL);
				SpinWait pause = new();

				while (WaitProcess(process, out _, WNOHANG) == 0 && TimeProvider.System.GetElapsedTime(started) < OrphanTime)
				{
					pause.SpinOnce();
				}

				foreach (int child in tree[process])
				{
					next.Enqueue(child);
				}
			}
		}
	}

	// The real user id is the first of the Uid line of proc_pid_status(5). The name above it is escaped there, so that no
	// process writes a line of its own.
	private static bool IsRunBy(int process, uint account)
	{
		try
		{
			string? line = File.ReadLines(string.Create(CultureInfo.InvariantCulture, $"/proc/{process}/status"))
				.FirstOrDefault(static line => line.StartsWith("Uid:", StringComparison.Ordinal));

			return line is not null
				&& uint.TryParse(line.Split('\t')[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint real)
				&& real == account;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}

	// The children of each process, as they are now.
	private static ILookup<int, int> Processes()
	{
		List<(int Parent, int Process)> all = [];

		foreach (string path in Directory.EnumerateDirectories("/proc"))
		{
			if (int.TryParse(Path.GetFileName(path.AsSpan()), NumberStyles.None, CultureInfo.InvariantCulture, out int process)
				&& Parent(process) is { } parent)
			{
				all.Add((parent, process));
			}
		}

		return all.ToLookup(static one => one.Parent, static one => one.Process);
	}

	// From the stat file of proc(5): after the name, which may hold anything, the state and the parent. Without one the
	// process ended.
	private static int? Parent(int process)
	{
		try
		{
			string line = File.ReadAllText(string.Create(CultureInfo.InvariantCulture, $"/proc/{process}/stat"));
			string[] fields = line[(line.LastIndexOf(')') + 2)..].Split(' ', 3);

			return int.Parse(fields[1], CultureInfo.InvariantCulture);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	private static uint[] Groups(uint primary)
	{
		int count = GetGroups(0, []);
		uint[] held = new uint[Math.Max(count, 0)];

		if (count < 0 || GetGroups(held.Length, held) != count)
		{
			throw new IOException("The groups of the session cannot be read: " + Marshal.GetLastPInvokeErrorMessage());
		}

		return [primary, .. held.Where(group => group != primary).Distinct()];
	}

	[LibraryImport("libc", EntryPoint = "prctl")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int ProcessControl(int option, nuint first, nuint second, nuint third, nuint fourth);

	[LibraryImport("libc", EntryPoint = "waitpid")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int WaitProcess(int process, out int status, int options);

	[LibraryImport("libc", EntryPoint = "kill")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int Kill(int process, int signal);

	[LibraryImport("libc", EntryPoint = "getgroups", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int GetGroups(int size, [Out] uint[] groups);
}
