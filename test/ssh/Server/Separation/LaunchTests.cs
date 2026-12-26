// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>A network process gets its two descriptors and its short environment, and nothing else of the server.</summary>
/// <remarks>
/// <para>The children are system programs, which are looked at or write what they find to the channel.</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LaunchTests
{
	private const string SHELL = "/bin/sh";

	// The fcntl(2) command that duplicates a descriptor without close-on-exec.
	private const int F_DUPFD = 0;

	/// <summary>TC-SEPARATION-001: the descriptors are 0 to 4, whatever the server holds inheritable.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-001")]
	public async Task Launch_WithClient_ChildHasTheFixedDescriptorsOnly()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Skip("Linux only.");
			return;
		}

		using Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		listener.Listen();
		using Socket peer = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		await peer.ConnectAsync(listener.LocalEndPoint!, TestContext.Current.CancellationToken);
		using Socket client = await listener.AcceptAsync(TestContext.Current.CancellationToken);

		// Two descriptors the server holds without close-on-exec, one of them far above the fixed ones.
		using SafeFileHandle inheritable =
			File.OpenHandle("/dev/zero", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Inheritable);
		int high = SshSeparationNative.Control(inheritable, F_DUPFD, 200);

		try
		{
			Assert.True(high >= 200);
			Assert.False(ClosesOnExecution((int)inheritable.DangerousGetHandle()));
			Assert.False(ClosesOnExecution(high));

			// A program that opens nothing of its own, looked at from outside: a shell would add descriptors.
			await using SshNetworkProcess process = await SshNetworkLauncher.StartAsync("/bin/sleep", ["60"], client);
			string[] expected = ["0", "1", "2", "3", "4"];
			Dictionary<string, string> descriptors = DescriptorsOf(process.Id);

			// The loader of the program opens its libraries and closes them again. What was inherited stays.
			for (int look = 0; look < 500 && !descriptors.Keys.Order(StringComparer.Ordinal).SequenceEqual(expected); look++)
			{
				await Task.Delay(20, TestContext.Current.CancellationToken);
				descriptors = DescriptorsOf(process.Id);
			}

			process.Kill();

			Assert.Equal(expected, descriptors.Keys.Order(StringComparer.Ordinal));
			Assert.All(["0", "1", "2"], number => Assert.Equal("/dev/null", descriptors[number]));
			Assert.StartsWith("socket:", descriptors["3"], StringComparison.Ordinal);
			Assert.Equal(new FileInfo($"/proc/self/fd/{client.SafeHandle.DangerousGetHandle()}").LinkTarget, descriptors["4"]);
		}
		finally
		{
			_ = SshSeparationNative.Close(high);
		}
	}

	/// <summary>TC-SEPARATION-002: the environment holds what the launcher lists, with diagnostics off.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-002")]
	public async Task Launch_Environment_IsBuiltFromNothing()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Skip("Linux only.");
			return;
		}

		string output = await RunAsync("tr '\\0' '\\n' < /proc/$$/environ >&3; exit 0", client: null);
		string[] variables = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

		// Nothing such as HOME or PATH of the server is among them.
		Assert.Equal(SshNetworkLauncher.EnvironmentOfChild(), variables);
		Assert.Contains("DOTNET_EnableDiagnostics=0", variables);
	}

	/// <summary>TC-SEPARATION-003: an ended process is reaped with its code, and a killed one with its signal.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-003")]
	public async Task Launch_EndedOrKilled_IsReaped()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Skip("Linux only.");
			return;
		}

		await using SshNetworkProcess ended = await SshNetworkLauncher.StartAsync(SHELL, ["-c", "exit 7"]);
		await using SshNetworkProcess killed = await SshNetworkLauncher.StartAsync(SHELL, ["-c", "read line <&3"]);
		killed.Kill();

		Assert.Equal(7, await ended.Exited.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
		Assert.Equal(128 + 9, await killed.Exited.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));

		// Reaped: the system knows no such child any more, not even as a zombie.
		Assert.False(Directory.Exists($"/proc/{killed.Id}"));
	}

	/// <summary>TC-SEPARATION-004: only the marker makes a program a network process, and then all of it must be there.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-004")]
	public async Task Launch_Arguments_MarkerDecides()
	{
		Assert.False(await SshServerProcess.TryRunChildAsync([], Unused, TestContext.Current.CancellationToken));
		Assert.False(await SshServerProcess.TryRunChildAsync(["monitor"], Unused, TestContext.Current.CancellationToken));
		Assert.Throws<ArgumentException>(static () => SshNetworkArguments.Parse([SshNetworkArguments.MARKER]));
		Assert.Throws<ArgumentException>(static () => SshNetworkArguments.Parse([SshNetworkArguments.MARKER, "1", "other", ""]));

		SshNetworkArguments? read = SshNetworkArguments.Parse(
			SshNetworkArguments.Compose(new SshNetworkCommand("program", []), SshNetworkArguments.CHECK, "second", account: null));

		Assert.Equal(new SshNetworkArguments(Environment.ProcessId, SshNetworkArguments.CHECK, "second"), read);

		static IServiceProvider Unused() => throw new InvalidOperationException("Not a network process.");
	}

	/// <summary>TC-SEPARATION-043: killing a process kills what it started.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-043")]
	public async Task Launch_Killed_TakesItsGroupWithIt()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Skip("Linux only.");
			return;
		}

		await using SshNetworkProcess process = await SshNetworkLauncher.StartAsync(SHELL, ["-c", "sleep 60 & echo $! >&3; read line <&3"]);
		int started = await ReadProcessAsync(process);

		process.Kill();

		await AssertGoneAsync(started);
	}

	/// <summary>TC-SEPARATION-044: what an ended process left running is killed.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-044")]
	public async Task Launch_Ended_LeavesNothingOfItsGroup()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Skip("Linux only.");
			return;
		}

		await using SshNetworkProcess process = await SshNetworkLauncher.StartAsync(SHELL, ["-c", "sleep 60 & echo $! >&3; exit 0"]);
		int started = await ReadProcessAsync(process);

		Assert.Equal(0, await process.Exited.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
		await AssertGoneAsync(started);
	}

	[SupportedOSPlatform("linux")]
	private static async Task<int> ReadProcessAsync(SshNetworkProcess process)
	{
		using StreamReader reader = new(process.Channel, Encoding.UTF8, leaveOpen: true);
		string? line = await reader.ReadLineAsync(TestContext.Current.CancellationToken);

		return int.Parse(Assert.IsType<string>(line), CultureInfo.InvariantCulture);
	}

	// Gone, or a zombie until whoever adopted it looks.
	private static async Task AssertGoneAsync(int process)
	{
		using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		bound.CancelAfter(TimeSpan.FromSeconds(30));

		while (IsRunning(process))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), bound.Token);
		}
	}

	private static bool IsRunning(int process)
	{
		try
		{
			string status = File.ReadAllText($"/proc/{process}/stat");

			// proc(5): the state follows the name, which is in parentheses.
			return status[status.LastIndexOf(')') + 2] is not ('Z' or 'X');
		}
		catch (IOException)
		{
			return false;
		}
	}

	// The flags are in octal; 02000000 is O_CLOEXEC.
	private static bool ClosesOnExecution(int descriptor)
	{
		string flags = File.ReadLines($"/proc/self/fdinfo/{descriptor}").First(static line => line.StartsWith("flags:", StringComparison.Ordinal));

		return (Convert.ToInt32(flags["flags:".Length..].Trim(), 8) & 0x80000) != 0;
	}

	private static Dictionary<string, string> DescriptorsOf(int process) =>
		Directory.EnumerateFileSystemEntries($"/proc/{process}/fd").ToDictionary(
			static entry => Path.GetFileName(entry),
			static entry => new FileInfo(entry).LinkTarget ?? "",
			StringComparer.Ordinal);

	[SupportedOSPlatform("linux")]
	private static async Task<string> RunAsync(string script, Socket? client)
	{
		await using SshNetworkProcess process = await SshNetworkLauncher.StartAsync(SHELL, ["-c", script], client);
		using StreamReader reader = new(process.Channel, Encoding.UTF8, leaveOpen: true);

		return await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
	}
}
