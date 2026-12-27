// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>Starts a Windows network process and hands it its client.</summary>
/// <remarks>
/// <para>
/// The process inherits one handle, its end of the channel, whose value is in <see cref="CHANNEL_VARIABLE"/>, and has no
/// standard streams. Its environment is built from nothing: the folders of the system, diagnostics off, and what the
/// runtime needs to start. A restricted process runs under the token of <see cref="SshWindowsToken"/> with a descriptor
/// that admits SYSTEM only, so no other network process can open it; without restriction it runs under the token of this
/// process.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class SshWindowsNetworkLauncher
{
	public const string CHANNEL_VARIABLE = "GOLDBULL_SSH_CHANNEL";

	/// <summary>Starts a program.</summary>
	/// <param name="path">The full path of the executable.</param>
	/// <param name="arguments">Its arguments, without the name of the program.</param>
	/// <param name="restricted">Whether it runs under the restricted token.</param>
	/// <param name="client">What it is handed; a socket or pipe in it is closed here.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the process and the channel to it.</returns>
	/// <exception cref="IOException">Thrown when the program cannot be started or given its client.</exception>
	public static async Task<SshNetworkProcess> StartAsync(
		string path,
		IReadOnlyList<string> arguments,
		bool restricted,
		SshWindowsClient client = default,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentNullException.ThrowIfNull(arguments);
		(NamedPipeServerStream near, SafePipeHandle far) = await SshWindowsPipePair.CreateAsync(cancellationToken).ConfigureAwait(false);
		SshWindowsNetworkProcess process;
		SafeProcessHandle handle;

		try
		{
			using (far)
			{
				(handle, process) = Start(path, arguments, restricted, far, near);
			}
		}
		catch
		{
			await near.DisposeAsync().ConfigureAwait(false);

			throw;
		}

		try
		{
			await SshWindowsHandover.WriteAsync(process.Channel, client, handle, process.Id, cancellationToken).ConfigureAwait(false);
		}
		catch (IOException exception)
		{
			// Asked before the kill, which would give its own exit code.
			string ending = await process.EndingAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
			process.Kill();
			await process.DisposeAsync().ConfigureAwait(false);

			throw new IOException("The network process could not be given its client." + ending, exception);
		}
		catch
		{
			process.Kill();
			await process.DisposeAsync().ConfigureAwait(false);

			throw;
		}

		return process;
	}

	/// <summary>Gets the environment of a network process.</summary>
	/// <param name="channel">The value of its channel handle.</param>
	/// <returns>Each variable as name, equals sign and value.</returns>
	public static IReadOnlyList<string> EnvironmentOfChild(nint channel)
	{
		// Off: the runtime otherwise opens a channel through which another process can ask it to do things.
		List<string> environment =
		[
			"DOTNET_EnableDiagnostics=0",
			CHANNEL_VARIABLE + "=" + ((long)channel).ToString(CultureInfo.InvariantCulture),
		];
		Copy(environment, "SystemRoot");
		Copy(environment, "SystemDrive");
		Copy(environment, "windir");
		Copy(environment, "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT");

		if (SshNetworkLauncherRuntime.Root() is { } root)
		{
			environment.Add("DOTNET_ROOT=" + root);
		}

		return environment;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The process object owns the job; a failed start disposes it.")]
	private static (SafeProcessHandle Handle, SshWindowsNetworkProcess Process) Start(
		string path,
		IReadOnlyList<string> arguments,
		bool restricted,
		SafePipeHandle far,
		Stream near)
	{
		SafeFileHandle job = SshWindowsProcessStart.CreateJob();

		try
		{
			using SafeAccessTokenHandle? token = restricted ? Token() : null;
			(SafeProcessHandle process, int id) = SshWindowsProcessStart.Start(
				token,
				path,
				arguments,
				EnvironmentOfChild,
				far,
				job,
				restricted ? SshWindowsToken.SYSTEM_ONLY : null);

			return (process, new SshWindowsNetworkProcess(process, id, job, near));
		}
		catch
		{
			job.Dispose();

			throw;
		}
	}

	private static SafeAccessTokenHandle Token()
	{
		// Both are held by SYSTEM and disabled until asked for.
		SshWindowsToken.EnablePrivileges("SeAssignPrimaryTokenPrivilege", "SeIncreaseQuotaPrivilege");

		return SshWindowsToken.Create();
	}

	private static void Copy(List<string> environment, string name)
	{
		if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value)
		{
			environment.Add(name + "=" + value);
		}
	}
}
