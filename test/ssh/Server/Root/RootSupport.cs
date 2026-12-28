// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Root;

/// <summary>What the tests that need root share. The accounts and files they name are made by container-setup.sh.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
internal static class RootSupport
{
	public const string SERVICE_ACCOUNT = "goldbull-ssh";
	public const string HOST = "GoldBull.Ssh.SeparationHost";

	public static string HostPath => Path.Combine(AppContext.BaseDirectory, HOST);

	public static void SkipUnlessRoot() => Assert.SkipUnless(OperatingSystem.IsLinux() && Environment.IsPrivilegedProcess, "Needs root on Linux.");

	/// <summary>Makes a folder that only root can change, outside the application folder, and everybody can read.</summary>
	public static string FolderOfRoot()
	{
		string folder = Path.Combine("/var/lib", "goldbull-ssh-tests-" + Guid.NewGuid().ToString("N"));

		// Test classes ask in a field initializer, so before their tests skip; an elevated Windows runner is privileged too.
		if (OperatingSystem.IsLinux() && Environment.IsPrivilegedProcess)
		{
			_ = Directory.CreateDirectory(folder);
			File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
				| UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
		}

		return folder;
	}

	public static SshLinuxAccount Account() => SshLinuxAccount.Find(SERVICE_ACCOUNT)!;

	/// <summary>Starts a network process of the service account and waits for its hello, after which it waits for the monitor.</summary>
	public static async Task<SshNetworkProcess> StartNetworkProcessAsync(System.Net.Sockets.Socket? client, CancellationToken cancellationToken)
	{
		SshNetworkProcess process = await SshNetworkLauncher.StartAsync(
			HostPath,
			SshNetworkArguments.Compose(new SshNetworkCommand(HostPath, []), SshNetworkArguments.SERVE, serverName: null, Account()),
			client);

		// The process says hello after it took the account, and before it reads anything of the client.
		Assert.IsType<SshMonitorHello>(await SshMonitorCodec.ReadAsync(process.Channel, SshMonitorSender.NetworkProcess, cancellationToken));

		return process;
	}

	/// <summary>Gets the status of every thread of a process.</summary>
	public static IReadOnlyList<string> ThreadStatuses(int process) =>
		[.. Directory.GetDirectories($"/proc/{process}/task").Select(static thread => File.ReadAllText(Path.Combine(thread, "status")))];

	/// <summary>Runs a program and gets its exit code.</summary>
	public static async Task<int> RunAsync(string program, string[] arguments, CancellationToken cancellationToken)
	{
		ProcessStartInfo start = new(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
		using Process process = Process.Start(start)!;
		Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
		Task<string> errors = process.StandardError.ReadToEndAsync(cancellationToken);
		await process.WaitForExitAsync(cancellationToken);
		TestContext.Current.TestOutputHelper?.WriteLine(await output + await errors);

		return process.ExitCode;
	}
}
