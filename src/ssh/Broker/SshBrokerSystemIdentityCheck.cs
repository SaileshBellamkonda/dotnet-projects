// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace GoldBull.Ssh.Broker;

/// <summary>
/// The built-in identity check: it asks the system for the user of the other end of a Unix socket or a named pipe, and
/// refuses anything else.
/// </summary>
/// <remarks>
/// Specification: none (GoldBull design). On Linux the user of the other end is SO_PEERCRED of the manual page unix(7);
/// on Windows, impersonation and the owner of a named pipe of the Win32 API.
/// </remarks>
internal sealed class SshBrokerSystemIdentityCheck : ISshBrokerIdentityCheck
{
	// The header asm-generic/socket.h, as on x64 and Arm64; elsewhere the answer is not three numbers and the other end is
	// refused. struct ucred is that of bits/socket.h.
	private const int SOL_SOCKET = 1;
	private const int SO_PEERCRED = 17;

	public async ValueTask<SshBrokerPeer> CheckClientAsync(Stream connection, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connection);

		if (OperatingSystem.IsLinux() && connection is NetworkStream network)
		{
			return Peer(network.Socket);
		}

		if (OperatingSystem.IsWindows() && connection is NamedPipeServerStream pipe)
		{
			return await PipeClientAsync(pipe, cancellationToken).ConfigureAwait(false);
		}

		return new SshBrokerPeer { IsCurrentUser = false };
	}

	public ValueTask<bool> CheckBrokerAsync(Stream connection, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connection);

		if (OperatingSystem.IsLinux() && connection is NetworkStream network)
		{
			return ValueTask.FromResult(Peer(network.Socket).IsCurrentUser);
		}

		return ValueTask.FromResult(OperatingSystem.IsWindows() && connection is NamedPipeClientStream pipe && OwnsPipe(pipe));
	}

	public ValueTask<bool> IsOwnEndpointAsync(string endpoint, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(endpoint);

		if (OperatingSystem.IsLinux())
		{
			return ValueTask.FromResult(SshBrokerNative.Status(endpoint) is SshBrokerFileStatus file && file.IsSocket && file.User == SshBrokerNative.EffectiveUser());
		}

		// A pipe has nothing to ask before it is opened; its owner is checked on the handle.
		return ValueTask.FromResult(OperatingSystem.IsWindows());
	}

	[SupportedOSPlatform("linux")]
	private static SshBrokerPeer Peer(Socket socket)
	{
		// The process id, the user id and the group id, 32 bits each.
		Span<byte> credentials = stackalloc byte[3 * sizeof(uint)];

		if (socket.GetRawSocketOption(SOL_SOCKET, SO_PEERCRED, credentials) != credentials.Length)
		{
			return new SshBrokerPeer { IsCurrentUser = false };
		}

		int process = MemoryMarshal.Read<int>(credentials);

		return new SshBrokerPeer
		{
			IsCurrentUser = MemoryMarshal.Read<uint>(credentials[sizeof(uint)..]) == SshBrokerNative.EffectiveUser(),
			ProcessId = process > 0 ? process : null,
		};
	}

	// The system names the user of a pipe client only after the server has read from the pipe. The four bytes of the
	// first length are read and handed on; nothing is made of them before the check has passed.
	[SupportedOSPlatform("windows")]
	private static async ValueTask<SshBrokerPeer> PipeClientAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
	{
		byte[] start = new byte[sizeof(uint)];
		await pipe.ReadExactlyAsync(start, cancellationToken).ConfigureAwait(false);
		SecurityIdentifier current = SshBrokerPipeEndpoint.CurrentUser();
		SecurityIdentifier? client = null;

		// It reverts when the delegate returns.
		pipe.RunAsClient(() =>
		{
			using WindowsIdentity identity = WindowsIdentity.GetCurrent();
			client = identity.User;
		});

		return new SshBrokerPeer
		{
			IsCurrentUser = client == current,
			ProcessId = SshBrokerNative.GetPipeClientProcess(pipe.SafePipeHandle, out uint process) ? (int)process : null,
			BytesRead = start,
		};
	}

	[SupportedOSPlatform("windows")]
	private static bool OwnsPipe(NamedPipeClientStream pipe) =>
		pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner && owner == SshBrokerPipeEndpoint.CurrentUser();
}
