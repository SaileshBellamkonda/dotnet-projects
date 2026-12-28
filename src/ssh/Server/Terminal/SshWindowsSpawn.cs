// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>Starts a program on Windows inside a job object, with no handle of the server but its own streams.</summary>
/// <remarks>
/// <para>
/// The job is named in the program's attributes, so that the program is in it from its first instruction and nothing it
/// starts is outside.
/// </para>
/// <para>Specification: RFC 4254 section 6.2.</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class SshWindowsSpawn
{
	/// <summary>A program that was started, and the server's ends of its streams.</summary>
	/// <param name="Process">The program.</param>
	/// <param name="Job">The job that holds it and whatever it starts.</param>
	/// <param name="Input">Where its input is written.</param>
	/// <param name="Output">Where its output is read.</param>
	/// <param name="Errors">Where its errors are read, or <see langword="null"/> with a console.</param>
	/// <param name="Console">Its console, or <see langword="null"/> without one.</param>
	public sealed record Started(
		SafeFileHandle Process,
		SafeFileHandle Job,
		SafeFileHandle Input,
		SafeFileHandle Output,
		SafeFileHandle? Errors,
		SshWindowsPseudoConsole? Console);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The lists own the handles until the program takes them.")]
	public static Started Start(
		string application,
		string commandLine,
		string environmentBlock,
		string directory,
		bool endChildren,
		SshTerminalSize? terminal)
	{
		List<SafeHandle> ours = [];
		List<SafeHandle> theirs = [];

		try
		{
			SafeFileHandle job = CreateJob(ours, endChildren);
			(SafeFileHandle inputRead, SafeFileHandle inputWrite) = Pipe(theirs, ours);
			(SafeFileHandle outputRead, SafeFileHandle outputWrite) = Pipe(ours, theirs);
			SafeFileHandle? errorsRead = null;
			SafeFileHandle? errorsWrite = null;
			SshWindowsPseudoConsole? console = null;

			if (terminal is { } size)
			{
				int result = SshWindowsNative.CreatePseudoConsole(Coordinates(size), inputRead, outputWrite, 0, out nint created);

				if (result < 0)
				{
					IOException failed = new($"CreatePseudoConsole failed with result 0x{result:X8}.", result);
					failed.Data["call"] = "CreatePseudoConsole";

					throw failed;
				}

				console = new SshWindowsPseudoConsole(created);

				// Closed first when the start fails: nothing is attached to it yet.
				ours.Insert(0, console);
			}
			else
			{
				(errorsRead, errorsWrite) = Pipe(ours, theirs);
				Inheritable(inputRead);
				Inheritable(outputWrite);
				Inheritable(errorsWrite);
			}

			SafeFileHandle process = Create(
				application,
				commandLine,
				environmentBlock,
				directory,
				job,
				console,
				console is null ? [inputRead, outputWrite, errorsWrite!] : []);

			return new Started(process, job, inputWrite, outputRead, errorsRead, console);
		}
		catch
		{
			// The pipes before the console, whose closing may wait until its output is closed.
			theirs.ForEach(static handle => handle.Dispose());
			ours.Reverse();
			ours.ForEach(static handle => handle.Dispose());

			throw;
		}
		finally
		{
			theirs.ForEach(static handle => handle.Dispose());
		}
	}

	public static SshWindowsNative.Coordinates Coordinates(SshTerminalSize size) => new()
	{
		// A console needs a size; a client that gives none gets the usual one.
		Columns = (short)(size.Columns == 0 ? 80 : Math.Min(size.Columns, (uint)short.MaxValue)),
		Rows = (short)(size.Rows == 0 ? 24 : Math.Min(size.Rows, (uint)short.MaxValue)),
	};

	private static SafeFileHandle CreateJob(List<SafeHandle> owner, bool endChildren)
	{
		SafeFileHandle job = SshWindowsNative.CreateJob(0, 0);
		owner.Add(job);

		if (job.IsInvalid)
		{
			throw Failed("CreateJobObjectW");
		}

		// No process may leave the job. With the limit, the last handle's closing ends them all, even if the server dies.
		SshWindowsNative.ExtendedLimits limits = new() { LimitFlags = endChildren ? SshWindowsNative.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE : 0 };

		return SshWindowsNative.SetJobLimits(job, SshWindowsNative.JOB_EXTENDED_LIMIT_INFORMATION, in limits, (uint)Marshal.SizeOf<SshWindowsNative.ExtendedLimits>())
			? job
			: throw Failed("SetInformationJobObject");
	}

	private static (SafeFileHandle Read, SafeFileHandle Write) Pipe(List<SafeHandle> readOwner, List<SafeHandle> writeOwner)
	{
		// Not inheritable, so that no other program the server starts gets them.
		if (!SshWindowsNative.CreatePipe(out SafeFileHandle read, out SafeFileHandle write, 0, 0))
		{
			throw Failed("CreatePipe");
		}

		readOwner.Add(read);
		writeOwner.Add(write);

		return (read, write);
	}

	private static void Inheritable(SafeFileHandle handle)
	{
		if (!SshWindowsNative.SetHandleInformation(handle, SshWindowsNative.HANDLE_FLAG_INHERIT, SshWindowsNative.HANDLE_FLAG_INHERIT))
		{
			throw Failed("SetHandleInformation");
		}
	}

	private static IOException Failed(string call)
	{
		int error = Marshal.GetLastPInvokeError();

		IOException failed = new($"{call} failed with error {error}: {Marshal.GetPInvokeErrorMessage(error)}", error);
		// The process of an account tells the server the call, and not the message.
		failed.Data["call"] = call;

		return failed;
	}

	// Either a console, or the three handles for input, output and errors, which alone are inherited.
	private static SafeFileHandle Create(
		string application,
		string commandLine,
		string environmentBlock,
		string directory,
		SafeFileHandle job,
		SshWindowsPseudoConsole? console,
		IReadOnlyList<SafeFileHandle> streams)
	{
		nint size = 0;
		_ = SshWindowsNative.InitializeAttributeList(0, 2, 0, ref size);
		nint list = Marshal.AllocHGlobal(size);

		// The values the list points to, which live as long as it does.
		nint jobs = Marshal.AllocHGlobal(nint.Size);
		nint handles = Marshal.AllocHGlobal(3 * nint.Size);
		nint line = Marshal.StringToHGlobalUni(commandLine);
		nint environment = Marshal.AllocHGlobal(environmentBlock.Length * sizeof(char));
		bool initialized = false;

		try
		{
			Marshal.Copy(environmentBlock.ToCharArray(), 0, environment, environmentBlock.Length);
			initialized = SshWindowsNative.InitializeAttributeList(list, 2, 0, ref size);

			if (!initialized)
			{
				throw Failed("InitializeProcThreadAttributeList");
			}

			Marshal.WriteIntPtr(jobs, job.DangerousGetHandle());
			Set(list, SshWindowsNative.ATTRIBUTE_JOB_LIST, jobs, nint.Size);

			// Standard handles are named even when empty, so that the server's own are never handed on.
			SshWindowsNative.StartupInformation startup = new()
			{
				Size = (uint)Marshal.SizeOf<SshWindowsNative.StartupInformation>(),
				Flags = SshWindowsNative.STARTF_USESTDHANDLES,
				AttributeList = list,
			};
			uint flags = SshWindowsNative.EXTENDED_STARTUPINFO_PRESENT | SshWindowsNative.CREATE_UNICODE_ENVIRONMENT;

			if (console is not null)
			{
				// A server started in a new process group ignores the interrupt key, and its programs would inherit that.
				_ = SshWindowsNative.SetControlHandler(0, false);

				// The value of this attribute is the console itself, not where it is stored.
				Set(list, SshWindowsNative.ATTRIBUTE_PSEUDOCONSOLE, console.DangerousGetHandle(), nint.Size);
			}
			else
			{
				for (int i = 0; i < streams.Count; i++)
				{
					Marshal.WriteIntPtr(handles, i * nint.Size, streams[i].DangerousGetHandle());
				}

				Set(list, SshWindowsNative.ATTRIBUTE_HANDLE_LIST, handles, streams.Count * nint.Size);
				startup.StandardInput = streams[0].DangerousGetHandle();
				startup.StandardOutput = streams[1].DangerousGetHandle();
				startup.StandardError = streams[2].DangerousGetHandle();

				// A console of its own, without a window: never the server's.
				flags |= SshWindowsNative.CREATE_NO_WINDOW;
			}

			// The path is given apart from the line, so that no part of the line is searched for a program.
			if (!SshWindowsNative.CreateProcess(application, line, 0, 0, console is null, flags, environment, directory, in startup, out SshWindowsNative.ProcessInformation process))
			{
				throw Failed($"CreateProcessW of '{application}'");
			}

			new SafeFileHandle(process.Thread, ownsHandle: true).Dispose();

			return new SafeFileHandle(process.Process, ownsHandle: true);
		}
		finally
		{
			if (initialized)
			{
				SshWindowsNative.DeleteAttributeList(list);
			}

			Marshal.FreeHGlobal(list);
			Marshal.FreeHGlobal(jobs);
			Marshal.FreeHGlobal(handles);
			Marshal.FreeHGlobal(line);
			Marshal.FreeHGlobal(environment);
			GC.KeepAlive(job);
			GC.KeepAlive(console);
			GC.KeepAlive(streams);
		}
	}

	private static void Set(nint list, nint attribute, nint value, int length)
	{
		if (!SshWindowsNative.UpdateAttribute(list, 0, attribute, value, length, 0, 0))
		{
			throw Failed("UpdateProcThreadAttribute");
		}
	}
}
