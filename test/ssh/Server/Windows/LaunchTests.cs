// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;
using GoldBull.Ssh.Server.Separation.Protocol;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Windows;

/// <summary>A Windows network process is started in a job, under its token, and closed to the others.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("windows")]
public sealed class LaunchTests
{
	// Any access to another process or thread is refused when the right asked for is not granted at all.
	private const uint THREAD_ALL_ACCESS = 0x1FFFFF;
	private const uint HANDLE_FLAG_INHERIT = 0x1;
	private const string HELLO = "said hello";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-WINDOWS-004: a network process cannot open another network process or its threads.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-WINDOWS-004")]
	public async Task Launch_Restricted_IsClosedToItsSiblings()
	{
		WindowsSupport.SkipUnlessSystem();

		await using SshNetworkProcess first = await StartAsync(restricted: true);
		await using SshNetworkProcess second = await StartAsync(restricted: true);
		// Each says hello first, so both run with their threads.
		await ReadHelloAsync(first);
		await ReadHelloAsync(second);
		using Process process = Process.GetProcessById(second.Id);
		int[] threads = [.. process.Threads.Cast<ProcessThread>().Select(static thread => thread.Id)];
		using SafeAccessTokenHandle sibling = SshWindowsToken.Create();

		WindowsIdentity.RunImpersonated(sibling, () =>
		{
			Assert.Throws<Win32Exception>(() =>
			{
				using Process other = Process.GetProcessById(second.Id);
				_ = other.Handle;
			});
			Assert.All(threads, static thread =>
			{
				nint handle = OpenThread(THREAD_ALL_ACCESS, inherit: false, thread);
				Assert.Equal(0, handle);
			});
		});
	}

	/// <summary>TC-WINDOWS-022: a restricted network process runs as far as its hello.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	/// <remarks>When it does not, the failure says how it and some variants of it ended, to tell what stops it.</remarks>
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-WINDOWS-022")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "OutcomeAsync takes the job over and disposes it.")]
	public async Task Launch_Restricted_SaysHello()
	{
		WindowsSupport.SkipUnlessSystem();
		SshWindowsToken.EnablePrivileges("SeAssignPrimaryTokenPrivilege", "SeIncreaseQuotaPrivilege");
		using SafeAccessTokenHandle token = SshWindowsToken.Create();

		string asMade = await OutcomeAsync(token, SshWindowsProcessStart.CreateJob(), SshWindowsToken.SYSTEM_ONLY);

		if (asMade == HELLO)
		{
			return;
		}

		using SafeAccessTokenHandle open = SshWindowsToken.Create();
		GrantByDefault(open, "D:P(A;;GA;;;SY)(A;;GA;;;LS)");
		using SafeAccessTokenHandle own = SshWindowsToken.Create();
		// SE_GROUP_LOGON_ID (winnt.h).
		string logon = SshWindowsToken.GroupsOf(own).First(static group => (group.Attributes & 0xC0000000) == 0xC0000000).Sid.Value;
		GrantByDefault(own, SshWindowsToken.SYSTEM_ONLY + "(A;;GA;;;" + logon + ")");
		string[] outcomes =
		[
			"as made: " + asMade,
			"no process descriptor: " + await OutcomeAsync(token, SshWindowsProcessStart.CreateJob(), security: null),
			"job without limits: " + await OutcomeAsync(token, SshWindowsSeparationNative.CreateJob(0, 0), SshWindowsToken.SYSTEM_ONLY),
			"environment of the server: " + await OutcomeAsync(token, SshWindowsProcessStart.CreateJob(), SshWindowsToken.SYSTEM_ONLY, inherit: true),
			"account in the default list: " + await OutcomeAsync(open, SshWindowsProcessStart.CreateJob(), SshWindowsToken.SYSTEM_ONLY),
			"logon session in the default list: " + await OutcomeAsync(own, SshWindowsProcessStart.CreateJob(), SshWindowsToken.SYSTEM_ONLY),
			"token of the server, not restricted: " + await OutcomeAsync(token: null, SshWindowsProcessStart.CreateJob(), security: null),
		];
		Assert.Fail(string.Join(Environment.NewLine, [.. Started(), "token as the server sees it: " + SshWindowsToken.Describe(token), .. outcomes]));
	}

	/// <summary>TC-WINDOWS-024: the number the token check knows the traversal privilege by is that of the system.</summary>
	[Fact]
	[Trait("Case", "TC-WINDOWS-024")]
	public void Privilege_Traversal_HasTheFixedNumber()
	{
		WindowsSupport.SkipUnlessWindows();

		Assert.True(SshWindowsSeparationNative.LookupPrivilegeValue(system: null, "SeChangeNotifyPrivilege", out long luid));
		Assert.Equal(SshWindowsSeparationNative.SE_CHANGE_NOTIFY_PRIVILEGE, luid);
	}

	/// <summary>TC-WINDOWS-005: a network process ends when it is killed, and its job with it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-WINDOWS-005")]
	public async Task Launch_Killed_Ends()
	{
		WindowsSupport.SkipUnlessWindows();

		await using SshNetworkProcess process = await StartAsync(restricted: false);

		process.Kill();

		_ = await process.Exited.WaitAsync(TimeSpan.FromSeconds(30), Token);
	}

	/// <summary>TC-WINDOWS-006: a process that was started without the server’s channel does nothing.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-WINDOWS-006")]
	public async Task Launch_WithoutTheChannel_DoesNothing()
	{
		WindowsSupport.SkipUnlessWindows();

		using Process process = Process.Start(new ProcessStartInfo(
			WindowsSupport.Host,
			SshNetworkArguments.Compose(new SshNetworkCommand(WindowsSupport.Host, []), SshNetworkArguments.SERVE, serverName: null, account: null))
		{
			UseShellExecute = false,
		})!;

		await process.WaitForExitAsync(Token);

		// The exit code of a process that no server started.
		Assert.Equal(2, process.ExitCode);
	}

	/// <summary>TC-WINDOWS-020: the job of a network process holds one process of bounded memory and ends it with the job.</summary>
	[Fact]
	[Trait("Case", "TC-WINDOWS-020")]
	public void CreateJob_Limits_OneProcessAndItsMemory()
	{
		WindowsSupport.SkipUnlessWindows();
		using SafeFileHandle job = SshWindowsProcessStart.CreateJob();

		Assert.True(QueryInformationJobObject(
			job,
			SshWindowsSeparationNative.JOB_EXTENDED_LIMIT_INFORMATION,
			out SshWindowsSeparationNative.ExtendedLimits limits,
			(uint)Marshal.SizeOf<SshWindowsSeparationNative.ExtendedLimits>(),
			returned: 0));

		Assert.Equal(
			SshWindowsSeparationNative.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE | SshWindowsSeparationNative.JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION
				| SshWindowsSeparationNative.JOB_OBJECT_LIMIT_ACTIVE_PROCESS | SshWindowsSeparationNative.JOB_OBJECT_LIMIT_PROCESS_MEMORY,
			limits.LimitFlags);
		Assert.Equal(1u, limits.ActiveProcessLimit);
		Assert.Equal((nuint)SshWindowsProcessStart.MEMORY_LIMIT, limits.ProcessMemoryLimit);
	}

	/// <summary>TC-WINDOWS-021: neither end of the channel pair can be inherited.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-WINDOWS-021")]
	public async Task PipePair_Created_IsNotInheritable()
	{
		WindowsSupport.SkipUnlessWindows();
		(NamedPipeServerStream near, SafePipeHandle far) = await SshWindowsPipePair.CreateAsync(Token);
		await using NamedPipeServerStream server = near;
		using SafePipeHandle client = far;

		Assert.True(GetHandleInformation(client, out uint flags));
		Assert.Equal(0u, flags & HANDLE_FLAG_INHERIT);
		Assert.True(GetHandleInformation(server.SafePipeHandle, out flags));
		Assert.Equal(0u, flags & HANDLE_FLAG_INHERIT);
	}

	// Starts the check of a network process by hand, so that each part of the start can be another one.
	// A process that refuses its identity says so in place of its hello and is gone.
	private static async Task ReadHelloAsync(SshNetworkProcess process)
	{
		SshMonitorHello hello = Assert.IsType<SshMonitorHello>(
			await SshMonitorCodec.ReadAsync(process.Channel, SshMonitorSender.NetworkProcess, Token));
		Assert.True(hello.ProtocolVersion == SshServerHandshake.VERSION, Encoding.UTF8.GetString(hello.Manifest));
	}

	// What the variants start, and which of the files the .NET host reads for it are there.
	private static IEnumerable<string> Started()
	{
		yield return "command line: " + SshWindowsProcessStart.CommandLine(
			WindowsSupport.Host,
			SshNetworkArguments.Compose(
				new SshNetworkCommand(WindowsSupport.Host, []), SshNetworkArguments.CHECK, serverName: null, account: null, restricted: true));
		yield return "working directory: " + Path.GetDirectoryName(WindowsSupport.Host);

		foreach (string extension in (string[])[".exe", ".dll", ".deps.json", ".runtimeconfig.json"])
		{
			string file = Path.ChangeExtension(WindowsSupport.Host, extension);
			yield return file + (File.Exists(file) ? " exists" : " is missing");
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The process object owns the channel and the job; a failed start disposes them.")]
	private static async Task<string> OutcomeAsync(SafeAccessTokenHandle? token, SafeFileHandle job, string? security, bool inherit = false)
	{
		(NamedPipeServerStream near, SafePipeHandle far) = await SshWindowsPipePair.CreateAsync(Token);
		SshWindowsNetworkProcess process;

		try
		{
			using (far)
			{
				(SafeProcessHandle handle, int id) = SshWindowsProcessStart.Start(
					token,
					WindowsSupport.Host,
					SshNetworkArguments.Compose(
						new SshNetworkCommand(WindowsSupport.Host, []), SshNetworkArguments.CHECK, serverName: null, account: null, restricted: token is not null),
					channel => inherit ? EnvironmentWithServers(channel) : SshWindowsNetworkLauncher.EnvironmentOfChild(channel),
					far,
					job,
					security);
				process = new SshWindowsNetworkProcess(handle, id, job, near);
			}
		}
		catch (IOException exception)
		{
			job.Dispose();
			await near.DisposeAsync();

			return exception.Message;
		}

		await using SshWindowsNetworkProcess started = process;

		try
		{
			using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(Token);
			bound.CancelAfter(TimeSpan.FromSeconds(30));
			await SshWindowsHandover.WriteAsync(started.Channel, default, process: null!, started.Id, bound.Token);
			return await SshMonitorCodec.ReadAsync(started.Channel, SshMonitorSender.NetworkProcess, bound.Token) switch
			{
				SshMonitorHello { ProtocolVersion: SshServerHandshake.VERSION } => HELLO,
				SshMonitorHello refused => "refused: " + Encoding.UTF8.GetString(refused.Manifest),
				_ => "no hello." + await started.EndingAsync(TimeSpan.FromSeconds(5)),
			};
		}
		catch (Exception exception) when (exception is IOException or SshException or OperationCanceledException)
		{
			return exception.GetType().Name + "." + await started.EndingAsync(TimeSpan.FromSeconds(5));
		}
		finally
		{
			started.Kill();
		}
	}

	private static List<string> EnvironmentWithServers(nint channel)
	{
		List<string> variables = [.. SshWindowsNetworkLauncher.EnvironmentOfChild(channel)];
		HashSet<string> names = new(variables.Select(static variable => variable.Split('=')[0]), StringComparer.OrdinalIgnoreCase);

		foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
		{
			if (names.Add((string)entry.Key))
			{
				variables.Add($"{entry.Key}={entry.Value}");
			}
		}

		return variables;
	}

	private static void GrantByDefault(SafeAccessTokenHandle token, string sddl)
	{
		RawAcl list = new RawSecurityDescriptor(sddl).DiscretionaryAcl!;
		byte[] bytes = new byte[list.BinaryLength];
		list.GetBinaryForm(bytes, 0);
		nint memory = Marshal.AllocHGlobal(nint.Size + bytes.Length);

		try
		{
			Marshal.Copy(bytes, 0, memory + nint.Size, bytes.Length);
			Marshal.WriteIntPtr(memory, memory + nint.Size);
			Assert.True(SshWindowsSeparationNative.SetTokenInformation(token, SshWindowsSeparationNative.TOKEN_DEFAULT_DACL_CLASS, memory, (uint)nint.Size));
		}
		finally
		{
			Marshal.FreeHGlobal(memory);
		}
	}

	private static async Task<SshNetworkProcess> StartAsync(bool restricted) =>
		await SshWindowsNetworkLauncher.StartAsync(
			WindowsSupport.Host,
			SshNetworkArguments.Compose(new SshNetworkCommand(WindowsSupport.Host, []), SshNetworkArguments.CHECK, serverName: null, account: null, restricted),
			restricted,
			cancellationToken: Token);

	[DllImport("kernel32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static extern nint OpenThread(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int thread);

	[DllImport("kernel32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool QueryInformationJobObject(
		SafeFileHandle job,
		int kind,
		out SshWindowsSeparationNative.ExtendedLimits limits,
		uint length,
		nint returned);

	[DllImport("kernel32.dll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetHandleInformation(SafePipeHandle handle, out uint flags);
}
