// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.FrontEnd;

/// <summary>Opens the feed pipe of a Windows server from a front end.</summary>
/// <remarks>
/// <para>
/// The front end asks for the rights of the list of the pipe and no more, and lets the server identify it only. It goes on
/// only when the pipe is owned by SYSTEM, which no unprivileged program can make it be
/// (<see href="https://learn.microsoft.com/en-us/windows/win32/ipc/named-pipe-security-and-access-rights">named pipe
/// security and access rights</see>).
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class SshWindowsFeedConnector
{
	// FILE_GENERIC_READ, FILE_WRITE_DATA and FILE_WRITE_ATTRIBUTES.
	private const uint ACCESS = 0x0012018B;

	private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(50);
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	/// <summary>Says whether the current identity, that of a thread that impersonates included, is privileged.</summary>
	/// <returns><see langword="true"/> for SYSTEM and for an administrator.</returns>
	public static bool IsPrivileged()
	{
		using WindowsIdentity identity = WindowsIdentity.GetCurrent();

		return identity.IsSystem || new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
	}

	/// <summary>Connects to the feed.</summary>
	/// <param name="name">The name of the pipe.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the stream and its handle.</returns>
	/// <exception cref="IOException">Thrown when the pipe cannot be opened.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the pipe is not the server's.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stream owns the handle, and the caller the stream.")]
	public static async Task<(NamedPipeClientStream Stream, SafePipeHandle Handle)> ConnectAsync(
		string name,
		CancellationToken cancellationToken = default)
	{
		if (!name.StartsWith(SshWindowsFrontEndListener.PREFIX, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The feed is a pipe of this computer, as {SshWindowsFrontEndListener.PREFIX}<name>.");
		}

		SafePipeHandle handle = await OpenAsync(name, cancellationToken).ConfigureAwait(false);
		NamedPipeClientStream stream;

		try
		{
			stream = new NamedPipeClientStream(PipeDirection.InOut, isAsync: true, isConnected: true, handle);
		}
		catch
		{
			handle.Dispose();

			throw;
		}

		try
		{
			IdentityReference? owner = stream.GetAccessControl().GetOwner(typeof(SecurityIdentifier));

			return owner is SecurityIdentifier sid && sid.IsWellKnown(WellKnownSidType.LocalSystemSid)
				? (stream, handle)
				: throw new InvalidOperationException("The feed is not the server's: another account made the pipe.");
		}
		catch
		{
			await stream.DisposeAsync().ConfigureAwait(false);

			throw;
		}
	}

	private static async Task<SafePipeHandle> OpenAsync(string name, CancellationToken cancellationToken)
	{
		SshWindowsSeparationNative.SecurityAttributes attributes = new()
		{
			Length = (uint)Marshal.SizeOf<SshWindowsSeparationNative.SecurityAttributes>(),
		};
		DateTime deadline = DateTime.UtcNow + Patience;

		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();
			SafePipeHandle handle = SshWindowsSeparationNative.OpenPipe(
				name,
				ACCESS,
				share: 0,
				in attributes,
				SshWindowsSeparationNative.OPEN_EXISTING,
				SshWindowsSeparationNative.FILE_FLAG_OVERLAPPED | SshWindowsSeparationNative.SECURITY_IDENTIFICATION,
				template: 0);

			if (!handle.IsInvalid)
			{
				return handle;
			}

			int error = Marshal.GetLastPInvokeError();
			handle.Dispose();

			// Every instance is taken for the moment; the server makes the next one at once.
			if (error != SshWindowsSeparationNative.ERROR_PIPE_BUSY || DateTime.UtcNow > deadline)
			{
				throw new IOException("Could not open the front end feed: " + Marshal.GetPInvokeErrorMessage(error), error);
			}

			await Task.Delay(Pause, cancellationToken).ConfigureAwait(false);
		}
	}
}
