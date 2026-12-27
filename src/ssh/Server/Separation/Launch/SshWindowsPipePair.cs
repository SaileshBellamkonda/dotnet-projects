// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>A connected pair of pipe ends: one this process uses, one that another process is to use.</summary>
/// <remarks>
/// <para>
/// The far end is opened for overlapped use and never used here, so that the process it is handed to can bind it to its
/// own completion port: a handle that was bound in one process cannot be bound in another
/// (<see href="https://learn.microsoft.com/en-us/windows/win32/fileio/i-o-completion-ports">I/O completion ports</see>).
/// The pipe has a random name, admits this account only and takes one client, so nobody else can take either end.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class SshWindowsPipePair
{
	/// <summary>Makes a pair.</summary>
	/// <param name="inheritable">Whether a new process inherits the far end.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the near stream and the far handle.</returns>
	/// <exception cref="IOException">Thrown when the pipe cannot be made.</exception>
	public static async Task<(NamedPipeServerStream Near, SafePipeHandle Far)> CreateAsync(
		bool inheritable,
		CancellationToken cancellationToken = default)
	{
		string name = "goldbull-ssh-" + Guid.NewGuid().ToString("N");
		NamedPipeServerStream near = new(
			name,
			PipeDirection.InOut,
			maxNumberOfServerInstances: 1,
			PipeTransmissionMode.Byte,
			PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
			inBufferSize: 65536,
			outBufferSize: 65536);
		SafePipeHandle? far = null;

		try
		{
			SshWindowsSeparationNative.SecurityAttributes attributes = new()
			{
				Length = (uint)Marshal.SizeOf<SshWindowsSeparationNative.SecurityAttributes>(),
				Inherit = inheritable ? 1 : 0,
			};
			far = SshWindowsSeparationNative.OpenPipe(
				@"\\.\pipe\" + name,
				SshWindowsSeparationNative.GENERIC_READ | SshWindowsSeparationNative.GENERIC_WRITE,
				share: 0,
				in attributes,
				SshWindowsSeparationNative.OPEN_EXISTING,
				SshWindowsSeparationNative.FILE_FLAG_OVERLAPPED | SshWindowsSeparationNative.SECURITY_IDENTIFICATION,
				template: 0);

			if (far.IsInvalid)
			{
				int error = Marshal.GetLastPInvokeError();

				throw new IOException("Could not open a pipe: " + Marshal.GetPInvokeErrorMessage(error), error);
			}

			// The client is there already, so this completes at once.
			await near.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);

			return (near, far);
		}
		catch
		{
			far?.Dispose();
			await near.DisposeAsync().ConfigureAwait(false);

			throw;
		}
	}
}
