// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// An agent endpoint on a Windows named pipe that only the current user can reach.
/// </summary>
/// <remarks>
/// <para>
/// The pipe is made with CreateNamedPipeW and PIPE_REJECT_REMOTE_CLIENTS, which the pipe classes of .NET do not set, so a
/// client over the network is refused even with the credentials of the user
/// (<see href="https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-createnamedpipew">CreateNamedPipe</see>).
/// </para>
/// <para>
/// Specification: RFC 9987 sections 6 and 10.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed partial class SshNamedPipeAgentListener : ISshAgentListener
{
	private const string PREFIX = @"\\.\pipe\";

	// winbase.h.
	private const uint PIPE_ACCESS_DUPLEX = 0x3;
	private const uint FILE_FLAG_FIRST_PIPE_INSTANCE = 0x0008_0000;
	private const uint FILE_FLAG_OVERLAPPED = 0x4000_0000;
	private const uint PIPE_REJECT_REMOTE_CLIENTS = 0x8;
	private const uint PIPE_UNLIMITED_INSTANCES = 255;

	private readonly string _name;
	private readonly PipeSecurity _security = new();
	private readonly CancellationTokenSource _stop = new();
	private readonly Lock _gate = new();

	// The instance the next client connects to. There is one at any time, so the name stays taken.
	private NamedPipeServerStream? _next;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshNamedPipeAgentListener"/> class, which listens from then on.
	/// </summary>
	/// <param name="pipeName">The name of the pipe; <see langword="null"/> for a name no one else has.</param>
	/// <exception cref="IOException">
	/// Thrown when the pipe cannot be made, for one because the name is taken, or its access cannot be limited to the
	/// current user.
	/// </exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever fails, no pipe is opened.")]
	public SshNamedPipeAgentListener(string? pipeName = null)
	{
		_name = pipeName is null ? "sshagent" + RandomNumberGenerator.GetHexString(32, lowercase: true)
			: pipeName.StartsWith(PREFIX, StringComparison.OrdinalIgnoreCase) ? pipeName[PREFIX.Length..]
			: pipeName;
		Address = PREFIX + _name;

		try
		{
			using WindowsIdentity current = WindowsIdentity.GetCurrent();
			SecurityIdentifier user = current.User ?? throw new IOException("The current user has no security identifier.");
			_security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
			_security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
			_security.SetOwner(user);
			_next = Create(first: true);
		}
		catch (Exception exception)
		{
			_stop.Dispose();

			throw new IOException("The agent pipe could not be made with access for the current user only.", exception);
		}
	}

	/// <inheritdoc/>
	public string Address { get; }

	/// <inheritdoc/>
	public async ValueTask<ISshDuplex> AcceptAsync(CancellationToken cancellationToken = default)
	{
		while (true)
		{
			NamedPipeServerStream pipe;
			CancellationTokenSource either;

			lock (_gate)
			{
				ObjectDisposedException.ThrowIf(_next is null, this);
				pipe = _next;
				either = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, cancellationToken);
			}

			bool connected = false;

			using (either)
			{
				try
				{
					await pipe.WaitForConnectionAsync(either.Token).ConfigureAwait(false);
					connected = true;
				}
				catch (Exception) when (IsDisposed)
				{
					throw new ObjectDisposedException(nameof(SshNamedPipeAgentListener));
				}
				catch (IOException)
				{
					// A client that left before it was taken: the next instance takes over.
				}
			}

			lock (_gate)
			{
				ObjectDisposedException.ThrowIf(_next is null, this);

				// The new instance is made before the old one goes, so that the name is never free.
				_next = Create(first: false);
			}

			if (connected)
			{
				return new SshAgentStream(pipe, socket: null);
			}

			await pipe.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		NamedPipeServerStream? next;

		lock (_gate)
		{
			next = _next;
			_next = null;
		}

		if (next is not null)
		{
			await _stop.CancelAsync().ConfigureAwait(false);
			await next.DisposeAsync().ConfigureAwait(false);
			_stop.Dispose();
		}
	}

	private bool IsDisposed
	{
		get
		{
			lock (_gate)
			{
				return _next is null;
			}
		}
	}

	// The first instance fails when someone else has a pipe of the name, whose clients would be theirs.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stream owns the handle it is given.")]
	private unsafe NamedPipeServerStream Create(bool first)
	{
		byte[] descriptor = _security.GetSecurityDescriptorBinaryForm();

		fixed (byte* list = descriptor)
		{
			SecurityAttributes attributes = new() { Length = sizeof(SecurityAttributes), SecurityDescriptor = (nint)list };
			// Byte type, byte read mode and waiting are all zero.
			SafePipeHandle handle = CreateNamedPipe(
				PREFIX + _name,
				PIPE_ACCESS_DUPLEX | FILE_FLAG_OVERLAPPED | (first ? FILE_FLAG_FIRST_PIPE_INSTANCE : 0),
				PIPE_REJECT_REMOTE_CLIENTS,
				PIPE_UNLIMITED_INSTANCES,
				0,
				0,
				0,
				in attributes);

			if (handle.IsInvalid)
			{
				int error = Marshal.GetLastPInvokeError();
				handle.Dispose();

				throw new IOException($"CreateNamedPipeW failed with error {error}.");
			}

			try
			{
				return new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: false, handle);
			}
			catch
			{
				handle.Dispose();

				throw;
			}
		}
	}

	[LibraryImport("kernel32.dll", EntryPoint = "CreateNamedPipeW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial SafePipeHandle CreateNamedPipe(
		string name,
		uint openMode,
		uint pipeMode,
		uint maximumInstances,
		uint outBufferSize,
		uint inBufferSize,
		uint defaultTimeout,
		in SecurityAttributes attributes);

	// SECURITY_ATTRIBUTES of minwinbase.h.
	[StructLayout(LayoutKind.Sequential)]
	private struct SecurityAttributes
	{
		public int Length;
		public nint SecurityDescriptor;
		public int InheritHandle;
	}
}
