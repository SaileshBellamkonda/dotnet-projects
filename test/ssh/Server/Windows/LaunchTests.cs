// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
	// System error codes (winerror.h); 0 stands for a handle that was given.
	private const int OPENED = 0;
	private const int ERROR_ACCESS_DENIED = 5;
	// What OpenThread says of a thread that is gone.
	private const int ERROR_INVALID_PARAMETER = 87;
	private const uint HANDLE_FLAG_INHERIT = 0x1;
	private const string HELLO = "said hello";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-WINDOWS-004: a network process cannot open another network process or its threads.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	/// <remarks>
	/// Each right is asked for alone, with OpenProcess and OpenThread: <see cref="Process"/> says of a process it may not
	/// open that it is not running. READ_CONTROL is left out, which the owner of an object keeps.
	/// </remarks>
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-WINDOWS-004")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "StartByHandAsync takes the job over.")]
	public async Task Launch_Restricted_IsClosedToItsSiblings()
	{
		WindowsSupport.SkipUnlessSystem();
		// TERMINATE, CREATE_THREAD, VM_OPERATION, VM_READ, VM_WRITE, DUP_HANDLE, QUERY_LIMITED_INFORMATION, WRITE_DAC and
		// SYNCHRONIZE of a process; TERMINATE, SUSPEND_RESUME, GET_CONTEXT, SET_CONTEXT, SET_INFORMATION, SET_THREAD_TOKEN,
		// IMPERSONATE, QUERY_LIMITED_INFORMATION, WRITE_DAC and SYNCHRONIZE of a thread.
		uint[] processRights = [0x1, 0x2, 0x8, 0x10, 0x20, 0x40, 0x1000, 0x40000, 0x100000];
		uint[] threadRights = [0x1, 0x2, 0x8, 0x10, 0x20, 0x80, 0x100, 0x800, 0x40000, 0x100000];

		await using SshNetworkProcess sibling = await StartAsync(restricted: true);
		await ReadHelloAsync(sibling);
		SshWindowsToken.EnablePrivileges("SeAssignPrimaryTokenPrivilege", "SeIncreaseQuotaPrivilege");
		using SafeAccessTokenHandle token = SshWindowsToken.Create();
		// Differs in its descriptor only, which admits the account: what the probes can open.
		await using SshWindowsNetworkProcess open = await StartByHandAsync(token, SshWindowsProcessStart.CreateJob(), "D:P(A;;GA;;;SY)(A;;GA;;;LS)");
		await ReadHelloAsync(open);

		using Process process = Process.GetProcessById(sibling.Id);
		using Process control = Process.GetProcessById(open.Id);
		Assert.False(process.HasExited);
		int[] threads = [.. process.Threads.Cast<ProcessThread>().Select(static thread => thread.Id)];
		int[] controlThreads = [.. control.Threads.Cast<ProcessThread>().Select(static thread => thread.Id)];
		using SafeAccessTokenHandle asking = SshWindowsToken.Create();

		(int[] processes, int[] threaded, int[] allowed, bool[] allowedThreads) = WindowsIdentity.RunImpersonated(asking, () =>
		{
			using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
			{
				Assert.True(identity.User!.IsWellKnown(WellKnownSidType.LocalServiceSid));
			}

			return (
				processRights.Select(right => ProbeProcess(right, sibling.Id)).ToArray(),
				threads.SelectMany(thread => threadRights.Select(right => ProbeThread(right, thread))).ToArray(),
				processRights.Select(right => ProbeProcess(right, open.Id)).ToArray(),
				controlThreads.Select(thread => threadRights.All(right => ProbeThread(right, thread) == OPENED)).ToArray());
		});

		// Exit is final: a sibling that runs now ran while it was asked for.
		Assert.False(process.HasExited, "The sibling ended." + await sibling.EndingAsync(TimeSpan.Zero));
		Assert.All(allowed, static error => Assert.Equal(OPENED, error));
		Assert.Contains(true, allowedThreads);
		Assert.All(processes, static error => Assert.Equal(ERROR_ACCESS_DENIED, error));
		Assert.All(threaded, static error => Assert.True(error is ERROR_ACCESS_DENIED or ERROR_INVALID_PARAMETER, $"Error {error}."));
		Assert.Contains(ERROR_ACCESS_DENIED, threaded);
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
	// Starts the check of a network process by hand, so that each part of the start can be another one, and hands it
	// nothing. The process takes the job over.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The process object owns the channel and the job; a failed start disposes them.")]
	private static async Task<SshWindowsNetworkProcess> StartByHandAsync(
		SafeAccessTokenHandle? token,
		SafeFileHandle job,
		string? security,
		bool inherit = false)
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
		catch
		{
			job.Dispose();
			await near.DisposeAsync();

			throw;
		}

		try
		{
			await SshWindowsHandover.WriteAsync(process.Channel, default, process: null!, process.Id, Token);
		}
		catch (IOException exception)
		{
			string ending = await process.EndingAsync(TimeSpan.FromSeconds(5));
			process.Kill();
			await process.DisposeAsync();

			throw new IOException(exception.Message + ending, exception);
		}

		return process;
	}

	private static int ProbeProcess(uint right, int id) => Probed(OpenProcess(right, inherit: false, id));

	private static int ProbeThread(uint right, int id) => Probed(OpenThread(right, inherit: false, id));

	private static int Probed(nint handle)
	{
		if (handle == 0)
		{
			return Marshal.GetLastPInvokeError();
		}

		_ = SshWindowsSeparationNative.CloseHandle(handle);

		return OPENED;
	}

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
		SshWindowsNetworkProcess process;

		try
		{
			process = await StartByHandAsync(token, job, security, inherit);
		}
		catch (IOException exception)
		{
			return exception.Message;
		}

		await using SshWindowsNetworkProcess started = process;

		try
		{
			using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(Token);
			bound.CancelAfter(TimeSpan.FromSeconds(30));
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
	private static extern nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int process);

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
