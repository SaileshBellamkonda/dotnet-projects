#nullable enable

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Runs a Windows process whose standard handles are given to it, which <see cref="Process" /> cannot do. It inherits
/// those three handles and nothing else.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsProcess
{
	private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(15);

	/// <summary>
	/// Runs a command and waits for its process to end.
	/// </summary>
	/// <param name="command">The command; the executable is searched for as <see cref="Process.Start()" /> does.</param>
	/// <param name="input">The standard input of the child.</param>
	/// <param name="output">The standard output of the child.</param>
	/// <param name="error">The standard error of the child.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the exit code.</returns>
	/// <exception cref="Win32Exception">The executable could not be started.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled. The process and its children are killed.</exception>
	public static async Task<int> RunAsync(CliCommand command, SafeFileHandle input, SafeFileHandle output, SafeFileHandle error, CancellationToken cancellationToken = default)
	{
		NativeMethods.ProcessInformation information = Start(WindowsCommandLine.Build(command.FileName, command.Arguments), [input, output, error]);
		using SafeProcessHandle process = new(information.Process, ownsHandle: true);
		new SafeWaitHandle(information.Thread, ownsHandle: true).Dispose();

		try
		{
			while (NativeMethods.WaitForSingleObject(process, 0) != NativeMethods.WaitObject0)
			{
				await Task.Delay(PollInterval, cancellationToken)
					.ConfigureAwait(false);
			}
		}
		catch
		{
			Kill(information.ProcessId);
			_ = NativeMethods.WaitForSingleObject(process, NativeMethods.Infinite);
			throw;
		}

		return NativeMethods.GetExitCodeProcess(process, out int exitCode) ? exitCode : throw new Win32Exception();
	}

	private static NativeMethods.ProcessInformation Start(string commandLine, SafeFileHandle[] handles)
	{
		IntPtr size = IntPtr.Zero;

		// The first call only says how much memory the list needs.
		_ = NativeMethods.InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);

		IntPtr attributes = Marshal.AllocHGlobal(size);
		IntPtr inherited = Marshal.AllocHGlobal(handles.Length * IntPtr.Size);
		bool initialized = false;

		try
		{
			initialized = NativeMethods.InitializeProcThreadAttributeList(attributes, 1, 0, ref size);

			if (!initialized)
			{
				throw new Win32Exception();
			}

			for (int index = 0; index < handles.Length; index++)
			{
				Marshal.WriteIntPtr(inherited, index * IntPtr.Size, handles[index].DangerousGetHandle());
			}

			if (!NativeMethods.UpdateProcThreadAttribute(attributes, 0, NativeMethods.ProcThreadAttributeHandleList, inherited, handles.Length * IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
			{
				throw new Win32Exception();
			}

			NativeMethods.StartupInfoEx startup = new()
			{
				Size = Marshal.SizeOf<NativeMethods.StartupInfoEx>(),
				Flags = NativeMethods.StartfUseStdHandles,
				StandardInput = handles[0].DangerousGetHandle(),
				StandardOutput = handles[1].DangerousGetHandle(),
				StandardError = handles[2].DangerousGetHandle(),
				AttributeList = attributes,
			};

			return Create(commandLine, handles, ref startup);
		}
		finally
		{
			if (initialized)
			{
				NativeMethods.DeleteProcThreadAttributeList(attributes);
			}

			Marshal.FreeHGlobal(inherited);
			Marshal.FreeHGlobal(attributes);
		}
	}

	// The handles are inheritable only for this call. Process.Start passes no handle list, so the lock keeps the starts of
	// this library out of that time.
	private static NativeMethods.ProcessInformation Create(string commandLine, SafeFileHandle[] handles, ref NativeMethods.StartupInfoEx startup)
	{
		using Lock.Scope scope = CliRunner.ProcessStartLock.EnterScope();

		try
		{
			foreach (SafeFileHandle handle in handles)
			{
				if (!NativeMethods.SetHandleInformation(handle, NativeMethods.HandleFlagInherit, NativeMethods.HandleFlagInherit))
				{
					throw new Win32Exception();
				}
			}

			return NativeMethods.CreateProcessW(
				null,
				(commandLine + '\0').ToCharArray(),
				IntPtr.Zero,
				IntPtr.Zero,
				inheritHandles: true,
				NativeMethods.CreateNoWindow | NativeMethods.ExtendedStartupInfoPresent,
				IntPtr.Zero,
				null,
				ref startup,
				out NativeMethods.ProcessInformation information)
				? information
				: throw new Win32Exception();
		}
		finally
		{
			// Nothing is thrown here: it would lose a process that was just created.
			foreach (SafeFileHandle handle in handles)
			{
				_ = NativeMethods.SetHandleInformation(handle, NativeMethods.HandleFlagInherit, 0);
			}
		}
	}

	private static void Kill(int processId)
	{
		try
		{
			// The open handle keeps the identifier from being used again.
			using Process process = Process.GetProcessById(processId);
			process.Kill(entireProcessTree: true);
		}
		catch (ArgumentException)
		{
			// It has ended.
		}
	}
}
