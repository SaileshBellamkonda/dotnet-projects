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
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal static partial class SshLinuxUserProcess
{
	// What the process has to end its programs once its channel closed; less than this helper has.
	private static readonly TimeSpan EndTime = TimeSpan.FromSeconds(20);

	/// <summary>Starts the process, answers the server and carries the channel until either end is gone.</summary>
	/// <param name="launcher">What starts the process.</param>
	/// <param name="server">The channel to the server.</param>
	/// <param name="session">The open session of the admitted account.</param>
	/// <remarks>It blocks the calling thread, which is that of the session.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever fails, the server is told that there is no process.")]
	public static void Run(ISshHelperProcessLauncher launcher, Stream server, SshLinuxPamSession session)
	{
		ISshHelperProcess process;

		try
		{
			uint user = uint.Parse(session.UserId!, NumberStyles.None, CultureInfo.InvariantCulture);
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
			CarryAsync(server, process.Channel).GetAwaiter().GetResult();
		}
		finally
		{
			// Closes the channel, at which the process ends its programs.
			process.DisposeAsync().AsTask().GetAwaiter().GetResult();

			if (!process.Exited.Wait(EndTime))
			{
				process.Kill();
				_ = process.Exited.Wait(EndTime / 4);
			}
		}
	}

	// Until the server or the process closes its end.
	private static async Task CarryAsync(Stream server, Stream process)
	{
		using CancellationTokenSource stop = new();
		Task down = server.CopyToAsync(process, stop.Token);
		Task up = process.CopyToAsync(server, stop.Token);
		_ = await Task.WhenAny(down, up).ConfigureAwait(false);
		await stop.CancelAsync().ConfigureAwait(false);
		await Task.WhenAll(down, up).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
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

	[LibraryImport("libc", EntryPoint = "getgroups", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int GetGroups(int size, [Out] uint[] groups);
}
