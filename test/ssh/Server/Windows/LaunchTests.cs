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
using System.Security.Principal;

using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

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
		await first.Channel.ReadExactlyAsync(new byte[1], Token);
		await second.Channel.ReadExactlyAsync(new byte[1], Token);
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
