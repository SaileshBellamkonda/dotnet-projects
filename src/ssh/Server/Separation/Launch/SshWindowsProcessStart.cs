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
	/// <summary>The most memory a network process may commit; far above what the limits of a connection let it hold.</summary>
	public const int MEMORY_LIMIT = 1 << 30;

	/// <summary>Makes a job that ends its processes with its last handle and holds one process of bounded memory.</summary>
	/// <param name="startsPrograms">
	/// Whether the process starts programs of its user: the job then ends them with its last handle and sets no other limit,
	/// so that they nest jobs of their own in it.
	/// </param>
	/// <returns>The handle of the job.</returns>
	/// <exception cref="IOException">Thrown when the system refuses.</exception>
	public static SafeFileHandle CreateJob(bool startsPrograms = false)
	{
		SafeFileHandle job = SshWindowsSeparationNative.CreateJob(0, 0);

		if (job.IsInvalid)
		{
			int error = Marshal.GetLastPInvokeError();
			job.Dispose();

			throw Failed("CreateJobObjectW", error);
		}

		SshWindowsSeparationNative.ExtendedLimits limits = new()
		{
			LimitFlags = SshWindowsSeparationNative.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
				| (startsPrograms
					? 0
					: SshWindowsSeparationNative.JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION
						| SshWindowsSeparationNative.JOB_OBJECT_LIMIT_ACTIVE_PROCESS
						| SshWindowsSeparationNative.JOB_OBJECT_LIMIT_PROCESS_MEMORY),
			ActiveProcessLimit = startsPrograms ? 0u : 1u,
			ProcessMemoryLimit = startsPrograms ? 0 : (nuint)MEMORY_LIMIT,
		};

		if (!SshWindowsSeparationNative.SetJobLimits(
			job, SshWindowsSeparationNative.JOB_EXTENDED_LIMIT_INFORMATION, in limits, (uint)Marshal.SizeOf<SshWindowsSeparationNative.ExtendedLimits>()))
		{
			int error = Marshal.GetLastPInvokeError();
			job.Dispose();

			throw Failed("SetInformationJobObject(limits)", error);
		}

		if (!startsPrograms)
		{
			RestrictUserInterface(job);
		}

		return job;
	}

	// A job with such limits cannot be put below another job
	// (https://learn.microsoft.com/en-us/windows/win32/procthread/nested-jobs), so a server that is in a job itself, as under
	// some service hosts and containers, gives its processes none rather than none of them starting.
	private static void RestrictUserInterface(SafeFileHandle job)
	{
		if (!SshWindowsSeparationNative.IsProcessInJob(SshWindowsSeparationNative.GetCurrentProcess(), 0, out bool nested) || nested)
		{
			return;
		}

		uint limits = SshWindowsSeparationNative.JOB_OBJECT_UILIMIT_ALL;

		if (!SshWindowsSeparationNative.SetJobRestrictions(job, SshWindowsSeparationNative.JOB_BASIC_UI_RESTRICTIONS, in limits, sizeof(uint)))
		{
			int error = Marshal.GetLastPInvokeError();
			job.Dispose();

			throw Failed("SetInformationJobObject(UI restrictions)", error);
		}
	}

	/// <summary>Starts a program.</summary>
	/// <param name="token">The token of the new process, or <see langword="null"/> for that of this process.</param>
	/// <param name="path">The full path of the executable.</param>
	/// <param name="arguments">Its arguments, without the name of the program.</param>
	/// <param name="environment">
	/// Gives each variable as name, equals sign and value, from the value the inherited handle has in the new process, or 0
	/// without one.
	/// </param>
	/// <param name="inherited">
	/// The one handle the process gets, or <see langword="null"/>. It is not inheritable itself: an inheritable copy exists
	/// only while the process is made. Another <c>CreateProcess</c> of this process that inherits without a handle list and
	/// runs in that moment gets the copy too, which the system offers no way to prevent.
	/// </param>
	/// <param name="job">The job the process runs in.</param>
	/// <param name="security">The security descriptor of the process and its first thread in SDDL, or <see langword="null"/>.</param>
	/// <param name="ownStation">
	/// Whether the process does not inherit the window station and desktop of this process. It then gets those of the logon
	/// session of its token, which the system makes, so that it shares no atom table, clipboard or desktop with this process
	/// or with another logon.
	/// </param>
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
		Func<nint, IReadOnlyList<string>> environment,
		SafeHandle? inherited,
		SafeFileHandle job,
		string? security,
		bool ownStation = false)
	{
		List<nint> memory = [];
		nint list = 0;
		bool initialized = false;
		SafePipeHandle? copy = null;

		try
		{
			int count = inherited is null ? 2 : 3;
			nint size = 0;
			_ = SshWindowsSeparationNative.InitializeAttributeList(0, count, 0, ref size);
			list = Marshal.AllocHGlobal(size);

			if (!SshWindowsSeparationNative.InitializeAttributeList(list, count, 0, ref size))
			{
				throw Failed("InitializeProcThreadAttributeList", Marshal.GetLastPInvokeError());
			}

			initialized = true;
			Attribute(list, SshWindowsSeparationNative.ATTRIBUTE_JOB_LIST, job.DangerousGetHandle(), memory);
			Mitigate(list, memory);

			nint attributes = security is null ? 0 : Descriptor(security, memory);
			SshWindowsSeparationNative.StartupInformation startup = new()
			{
				Size = (uint)Marshal.SizeOf<SshWindowsSeparationNative.StartupInformation>(),
				AttributeList = list,
				// An empty name, not none: none inherits (STARTUPINFOW; process connection to a window station).
				Desktop = ownStation ? Keep(Marshal.StringToHGlobalUni(string.Empty), memory) : 0,
			};
			nint application = Keep(Marshal.StringToHGlobalUni(path), memory);
			// CreateProcessW writes into the command line.
			nint commandLine = Keep(Marshal.StringToHGlobalUni(CommandLine(path, arguments)), memory);
			nint directory = Keep(Marshal.StringToHGlobalUni(Path.GetDirectoryName(path)), memory);
			const uint FLAGS = SshWindowsSeparationNative.DETACHED_PROCESS
				| SshWindowsSeparationNative.CREATE_UNICODE_ENVIRONMENT
				| SshWindowsSeparationNative.EXTENDED_STARTUPINFO_PRESENT;

			// Last, so that the copy lives no longer than the creation.
			if (inherited is not null)
			{
				copy = Inheritable(inherited);
				Attribute(list, SshWindowsSeparationNative.ATTRIBUTE_HANDLE_LIST, copy.DangerousGetHandle(), memory);
			}

			nint block = Keep(Marshal.StringToHGlobalUni(EnvironmentBlock(environment(copy?.DangerousGetHandle() ?? 0))), memory);
			SshWindowsSeparationNative.ProcessInformation created;
			bool started = token is null
				? SshWindowsSeparationNative.CreateProcess(
					application, commandLine, attributes, attributes, inherited is not null, FLAGS, block, directory, in startup, out created)
				: SshWindowsSeparationNative.CreateProcessAsUser(
					token, application, commandLine, attributes, attributes, inherited is not null, FLAGS, block, directory, in startup, out created);

			if (!started)
			{
				throw Failed((token is null ? "CreateProcessW" : "CreateProcessAsUserW") + $" of '{path}'", Marshal.GetLastPInvokeError());
			}

			_ = SshWindowsSeparationNative.CloseHandle(created.Thread);

			return (new SafeProcessHandle(created.Process, ownsHandle: true), (int)created.ProcessId);
		}
		finally
		{
			copy?.Dispose();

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

	private static SafePipeHandle Inheritable(SafeHandle handle)
	{
		using SafeProcessHandle self = new(SshWindowsSeparationNative.GetCurrentProcess(), ownsHandle: false);

		return SshWindowsSeparationNative.DuplicateHandle(
			self.DangerousGetHandle(), handle, self, out nint copy, 0, inherit: true, SshWindowsSeparationNative.DUPLICATE_SAME_ACCESS)
			? new SafePipeHandle(copy, ownsHandle: true)
			: throw Failed("DuplicateHandle of the channel", Marshal.GetLastPInvokeError());
	}

	// No extension point, such as a hook or a layered service provider, puts a library into the process, and it loads no
	// image that a low integrity process could have written (WinBase.h; UpdateProcThreadAttribute).
	private static void Mitigate(nint list, List<nint> memory)
	{
		nint value = Keep(Marshal.AllocHGlobal(sizeof(long)), memory);
		Marshal.WriteInt64(value, SshWindowsSeparationNative.MITIGATIONS);

		if (!SshWindowsSeparationNative.UpdateAttribute(list, 0, SshWindowsSeparationNative.ATTRIBUTE_MITIGATION_POLICY, value, sizeof(long), 0, 0))
		{
			throw Failed("UpdateProcThreadAttribute(mitigations)", Marshal.GetLastPInvokeError());
		}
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
			throw Failed("UpdateProcThreadAttribute", Marshal.GetLastPInvokeError());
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

	private static IOException Failed(string call, int error) =>
		new(string.Create(CultureInfo.InvariantCulture, $"{call} failed with error {error}: {Marshal.GetPInvokeErrorMessage(error)}"), error);
}
