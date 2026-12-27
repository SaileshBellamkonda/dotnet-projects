// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Text;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>Starts a program in a job of its own, with one inherited handle at most.</summary>
/// <remarks>
/// <para>
/// The process is in its job from its first instruction (<c>PROC_THREAD_ATTRIBUTE_JOB_LIST</c>): the job ends it when the
/// last handle of this process to the job is closed, so also when this process dies, and it lets the process start no
/// other one. Only the handles of the handle list are inherited
/// (<see href="https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects">job objects</see>,
/// <see href="https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-updateprocthreadattribute">UpdateProcThreadAttribute</see>).
/// The environment is built by the caller from nothing.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class SshWindowsProcessStart
{
	/// <summary>Makes a job that ends its processes with its last handle and holds one process.</summary>
	/// <returns>The handle of the job.</returns>
	/// <exception cref="IOException">Thrown when the system refuses.</exception>
	public static SafeFileHandle CreateJob()
	{
		SafeFileHandle job = SshWindowsSeparationNative.CreateJob(0, 0);

		if (job.IsInvalid)
		{
			int error = Marshal.GetLastPInvokeError();
			job.Dispose();

			throw Failed("make a job", error);
		}

		SshWindowsSeparationNative.ExtendedLimits limits = new()
		{
			LimitFlags = SshWindowsSeparationNative.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
				| SshWindowsSeparationNative.JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION
				| SshWindowsSeparationNative.JOB_OBJECT_LIMIT_ACTIVE_PROCESS,
			ActiveProcessLimit = 1,
		};

		if (!SshWindowsSeparationNative.SetJobLimits(
			job, SshWindowsSeparationNative.JOB_EXTENDED_LIMIT_INFORMATION, in limits, (uint)Marshal.SizeOf<SshWindowsSeparationNative.ExtendedLimits>()))
		{
			int error = Marshal.GetLastPInvokeError();
			job.Dispose();

			throw Failed("limit a job", error);
		}

		return job;
	}

	/// <summary>Starts a program.</summary>
	/// <param name="token">The token of the new process, or <see langword="null"/> for that of this process.</param>
	/// <param name="path">The full path of the executable.</param>
	/// <param name="arguments">Its arguments, without the name of the program.</param>
	/// <param name="environment">Each variable as name, equals sign and value.</param>
	/// <param name="inherited">The one handle the process gets, which has to be inheritable, or <see langword="null"/>.</param>
	/// <param name="job">The job the process runs in.</param>
	/// <param name="security">The security descriptor of the process and its first thread in SDDL, or <see langword="null"/>.</param>
	/// <returns>The handle of the process and its identifier.</returns>
	/// <exception cref="IOException">Thrown when the program cannot be started.</exception>
	/// <remarks>
	/// With a token the caller has to hold the privileges <c>SeAssignPrimaryTokenPrivilege</c> and
	/// <c>SeIncreaseQuotaPrivilege</c> and to have enabled them
	/// (<see href="https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-createprocessasuserw">CreateProcessAsUserW</see>).
	/// </remarks>
	public static (SafeProcessHandle Process, int Id) Start(
		SafeAccessTokenHandle? token,
		string path,
		IReadOnlyList<string> arguments,
		IReadOnlyList<string> environment,
		SafeHandle? inherited,
		SafeFileHandle job,
		string? security)
	{
		List<nint> memory = [];
		nint list = 0;
		bool initialized = false;

		try
		{
			int count = inherited is null ? 1 : 2;
			nint size = 0;
			_ = SshWindowsSeparationNative.InitializeAttributeList(0, count, 0, ref size);
			list = Marshal.AllocHGlobal(size);

			if (!SshWindowsSeparationNative.InitializeAttributeList(list, count, 0, ref size))
			{
				throw Failed("prepare the process", Marshal.GetLastPInvokeError());
			}

			initialized = true;
			Attribute(list, SshWindowsSeparationNative.ATTRIBUTE_JOB_LIST, job.DangerousGetHandle(), memory);

			if (inherited is not null)
			{
				Attribute(list, SshWindowsSeparationNative.ATTRIBUTE_HANDLE_LIST, inherited.DangerousGetHandle(), memory);
			}

			nint attributes = security is null ? 0 : Descriptor(security, memory);
			SshWindowsSeparationNative.StartupInformation startup = new()
			{
				Size = (uint)Marshal.SizeOf<SshWindowsSeparationNative.StartupInformation>(),
				AttributeList = list,
			};
			nint application = Keep(Marshal.StringToHGlobalUni(path), memory);
			// CreateProcessW writes into the command line.
			nint commandLine = Keep(Marshal.StringToHGlobalUni(CommandLine(path, arguments)), memory);
			nint block = Keep(Marshal.StringToHGlobalUni(EnvironmentBlock(environment)), memory);
			nint directory = Keep(Marshal.StringToHGlobalUni(Path.GetDirectoryName(path)), memory);
			const uint FLAGS = SshWindowsSeparationNative.DETACHED_PROCESS
				| SshWindowsSeparationNative.CREATE_UNICODE_ENVIRONMENT
				| SshWindowsSeparationNative.EXTENDED_STARTUPINFO_PRESENT;
			SshWindowsSeparationNative.ProcessInformation created;
			bool started = token is null
				? SshWindowsSeparationNative.CreateProcess(
					application, commandLine, attributes, attributes, inherited is not null, FLAGS, block, directory, in startup, out created)
				: SshWindowsSeparationNative.CreateProcessAsUser(
					token, application, commandLine, attributes, attributes, inherited is not null, FLAGS, block, directory, in startup, out created);

			if (!started)
			{
				throw Failed("start the network process", Marshal.GetLastPInvokeError());
			}

			_ = SshWindowsSeparationNative.CloseHandle(created.Thread);

			return (new SafeProcessHandle(created.Process, ownsHandle: true), (int)created.ProcessId);
		}
		finally
		{
			if (initialized)
			{
				SshWindowsSeparationNative.DeleteAttributeList(list);
			}

			Marshal.FreeHGlobal(list);
			memory.ForEach(Marshal.FreeHGlobal);
		}
	}

	/// <summary>Writes a command line that the C runtime splits back into the program and its arguments.</summary>
	/// <param name="path">The program.</param>
	/// <param name="arguments">Its arguments.</param>
	/// <returns>The command line.</returns>
	/// <remarks>
	/// The quoting is that of
	/// <see href="https://learn.microsoft.com/en-us/cpp/c-language/parsing-c-command-line-arguments">parsing C command-line arguments</see>.
	/// </remarks>
	public static string CommandLine(string path, IReadOnlyList<string> arguments)
	{
		StringBuilder line = new();
		Quote(line, path);

		foreach (string argument in arguments)
		{
			line.Append(' ');
			Quote(line, argument);
		}

		return line.ToString();
	}

	/// <summary>Writes the environment block of a process.</summary>
	/// <param name="variables">Each variable as name, equals sign and value.</param>
	/// <returns>The variables sorted by name, each ended by a zero; the string marshaller adds the last one.</returns>
	public static string EnvironmentBlock(IReadOnlyList<string> variables)
	{
		StringBuilder block = new();

		foreach (string variable in variables.Order(StringComparer.OrdinalIgnoreCase))
		{
			block.Append(variable).Append('\0');
		}

		// An empty block ends with two zeros.
		return block.Length == 0 ? "\0" : block.ToString();
	}

	private static void Quote(StringBuilder line, string argument)
	{
		int backslashes = 0;
		line.Append('"');

		foreach (char character in argument)
		{
			if (character == '\\')
			{
				backslashes++;

				continue;
			}

			// Before a quote every backslash is doubled, and one more escapes the quote.
			line.Append('\\', character == '"' ? (2 * backslashes) + 1 : backslashes).Append(character);
			backslashes = 0;
		}

		line.Append('\\', 2 * backslashes).Append('"');
	}

	private static nint Keep(nint value, List<nint> memory)
	{
		memory.Add(value);

		return value;
	}

	// The list keeps the address of the value, so the value stays until the process is made.
	private static void Attribute(nint list, nint attribute, nint handle, List<nint> memory)
	{
		nint value = Keep(Marshal.AllocHGlobal(nint.Size), memory);
		Marshal.WriteIntPtr(value, handle);

		if (!SshWindowsSeparationNative.UpdateAttribute(list, 0, attribute, value, nint.Size, 0, 0))
		{
			throw Failed("prepare the process", Marshal.GetLastPInvokeError());
		}
	}

	private static nint Descriptor(string sddl, List<nint> memory)
	{
		RawSecurityDescriptor descriptor = new(sddl);
		byte[] bytes = new byte[descriptor.BinaryLength];
		descriptor.GetBinaryForm(bytes, 0);
		nint data = Keep(Marshal.AllocHGlobal(bytes.Length), memory);
		Marshal.Copy(bytes, 0, data, bytes.Length);
		nint attributes = Keep(Marshal.AllocHGlobal(Marshal.SizeOf<SshWindowsSeparationNative.SecurityAttributes>()), memory);
		Marshal.StructureToPtr(
			new SshWindowsSeparationNative.SecurityAttributes
			{
				Length = (uint)Marshal.SizeOf<SshWindowsSeparationNative.SecurityAttributes>(),
				Descriptor = data,
			},
			attributes,
			fDeleteOld: false);

		return attributes;
	}

	private static IOException Failed(string what, int error) =>
		new(string.Create(CultureInfo.InvariantCulture, $"Could not {what}: {Marshal.GetPInvokeErrorMessage(error)}."), error);
}
