// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

using GoldBull.Utils.Processes;

namespace GoldBull.Workflow.Steps.PowerShell.Internal;

/// <summary>Starts <c>pwsh</c> with the fixed wrapper and reads what the wrapper reports.</summary>
/// <remarks>
/// The wrapper takes one JSON object on standard input, so no value of a request and no password is part of a command line. It reports in one line
/// that starts with a marker of this run, which the script cannot write to the standard output by accident.
/// </remarks>
internal sealed class PowerShellLauncher
{
	private const string WRAPPER = "Invoke-Script.ps1";

	// The child gets these of the worker and nothing else: pwsh needs them to start and to find ssh and its modules
	private static readonly string[] _inherited =
	[
		"PATH", "HOME", "TMPDIR", "LANG", "LC_ALL", "SystemRoot", "SystemDrive", "windir", "TEMP", "TMP", "USERPROFILE", "APPDATA", "LOCALAPPDATA",
		"ProgramData", "ProgramFiles", "COMPUTERNAME", "USERNAME", "USERDOMAIN",
	];

	/// <summary>Gets or sets what runs a program; the tests replace it.</summary>
	internal Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> RunProgram { get; set; } = ProcessRunner.RunAsync;

	/// <summary>Gets or sets what says whether the worker runs Windows; the tests replace it.</summary>
	internal Func<bool> IsWindows { get; set; } = OperatingSystem.IsWindows;

	/// <summary>Runs the wrapper once.</summary>
	/// <param name="pwshPath">The absolute path of pwsh.</param>
	/// <param name="input">Writes the members of the input object, the marker excepted.</param>
	/// <param name="workingDirectory">The folder the program starts in, or <see langword="null"/> for the folder of the wrapper.</param>
	/// <param name="timeout">How long the program may run.</param>
	/// <param name="limit">The most characters the wrapper keeps of each text.</param>
	/// <param name="cancellationToken">A token that ends the program and its child processes.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report of the wrapper.</returns>
	/// <exception cref="InvalidOperationException">The program could not be started, ran too long or reported nothing. No message holds its text.</exception>
	public async Task<PowerShellReport> RunAsync(
		string pwshPath, Action<Utf8JsonWriter> input, string? workingDirectory, TimeSpan timeout, int limit, CancellationToken cancellationToken)
	{
		string marker = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
		DirectoryInfo folder = CreatePrivateFolder();
		try
		{
			string wrapper = Path.Join(folder.FullName, WRAPPER);
			await WriteWrapperAsync(wrapper, cancellationToken).ConfigureAwait(false);

			ProcessRunRequest request = new()
			{
				FileName = pwshPath,
				Arguments = ["-NoLogo", "-NoProfile", "-NonInteractive", "-File", wrapper],
				WorkingDirectory = workingDirectory ?? folder.FullName,
				Environment = BuildEnvironment(),
				StandardInput = Serialize(marker, input, limit),
				Timeout = timeout,
				// Two texts of up to 3 bytes a character, in base64, and the line around them
				MaxOutputLength = (int)Math.Min(int.MaxValue / 2, (limit * 8L) + 4_096),
			};

			ProcessRunResult result;
			try
			{
				result = await RunProgram(request, cancellationToken).ConfigureAwait(false);
			}
			catch (Win32Exception exception)
			{
				throw new InvalidOperationException($"pwsh cannot be started (system error {exception.NativeErrorCode}).");
			}
			catch (ProcessNotEndedException exception)
			{
				throw new InvalidOperationException($"pwsh could not be ended and may still be running (process {exception.ProcessId}).");
			}

			if (result.TimedOut)
			{
				throw new InvalidOperationException($"The script ran longer than {timeout} and was ended. A remote command may still be running.");
			}

			return PowerShellReport.Parse(marker, result.StandardOutput)
				?? throw new InvalidOperationException($"pwsh ended with exit code {result.ExitCode} and reported no result.");
		}
		finally
		{
			Delete(folder);
		}
	}

	private static Dictionary<string, string> BuildEnvironment()
	{
		Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
		{
			["POWERSHELL_TELEMETRY_OPTOUT"] = "1",
			["POWERSHELL_UPDATECHECK"] = "Off",
		};
		foreach (string name in _inherited)
		{
			if (Environment.GetEnvironmentVariable(name) is { } value)
			{
				environment[name] = value;
			}
		}

		return environment;
	}

	private static string Serialize(string marker, Action<Utf8JsonWriter> input, int limit)
	{
		using MemoryStream stream = new();
		using (Utf8JsonWriter writer = new(stream))
		{
			writer.WriteStartObject();
			writer.WriteString("marker", marker);
			writer.WriteNumber("limit", limit);
			input(writer);
			writer.WriteEndObject();
		}

		return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
	}

	// Only the account of the worker may read or change the wrapper: on Unix the system creates the folder with 0700
	private static DirectoryInfo CreatePrivateFolder()
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("gb-pwsh-");
		if (OperatingSystem.IsWindows())
		{
			DirectorySecurity security = new();
			security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
			using WindowsIdentity identity = WindowsIdentity.GetCurrent();
			security.AddAccessRule(new FileSystemAccessRule(
				identity.User!, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
				PropagationFlags.None, AccessControlType.Allow));
			folder.SetAccessControl(security);
		}

		return folder;
	}

	private static async Task WriteWrapperAsync(string path, CancellationToken cancellationToken)
	{
		Stream resource = typeof(PowerShellLauncher).Assembly.GetManifestResourceStream(WRAPPER)
			?? throw new InvalidOperationException("The wrapper script is not part of the assembly.");
		await using (resource.ConfigureAwait(false))
		{
			FileStream file = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
			await using (file.ConfigureAwait(false))
			{
				await resource.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	// A folder that stays holds no secret and no value of a request
	private static void Delete(DirectoryInfo folder)
	{
		try
		{
			folder.Delete(recursive: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The system clears the temporary folder; failing the step for this would invite a second run
		}
	}
}
