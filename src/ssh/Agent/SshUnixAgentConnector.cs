// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Reaches an agent over a Unix domain socket.
/// </summary>
/// <remarks>
/// <para>
/// On Linux the process listening on the socket has to run as the user of this process or as root, and a socket of
/// anyone else is refused before anything is sent: whoever answers on the socket is offered to every server as the user's
/// agent. The system says who listens, so the check does not depend on the path. An agent behind another user id, such as
/// one passed into a container with other ids, needs a connector of the caller's own. Other systems than Linux have no
/// check here, and the rights of the socket and its directory are what protects it.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 6 and 10.
/// </para>
/// </remarks>
public sealed partial class SshUnixAgentConnector : ISshAgentConnector
{
	// The calls are those of the Linux manual pages unix(7), getsockopt(2) and geteuid(2); the numbers are those of the
	// header asm-generic/socket.h, as on x64 and Arm64, and struct ucred is that of bits/socket.h. Where they are not
	// these, the answer is not three numbers and the socket is refused.
	private const int SOL_SOCKET = 1;
	private const int SO_PEERCRED = 17;

	private readonly UnixDomainSocketEndPoint _endpoint;

	/// <summary>Initializes a new instance of the <see cref="SshUnixAgentConnector"/> class.</summary>
	/// <param name="path">The path of the socket, usually the value of <c>SSH_AUTH_SOCK</c>.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty or too long for a socket.</exception>
	public SshUnixAgentConnector(string path)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		_endpoint = new UnixDomainSocketEndPoint(path);
	}

	/// <inheritdoc/>
	/// <exception cref="IOException">
	/// Thrown when the agent cannot be reached or the socket belongs to another user.
	/// </exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stream owns the socket; disposed on failure.")]
	public async ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default)
	{
		Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

		try
		{
			await socket.ConnectAsync(_endpoint, cancellationToken).ConfigureAwait(false);

			if (OperatingSystem.IsLinux())
			{
				RequireTrustedPeer(socket);
			}

			return new SshAgentStream(new NetworkStream(socket, ownsSocket: true), socket);
		}
		catch (SocketException exception)
		{
			socket.Dispose();

			throw new IOException("The socket of the agent could not be reached.", exception);
		}
		catch
		{
			socket.Dispose();

			throw;
		}
	}

	[SupportedOSPlatform("linux")]
	private static void RequireTrustedPeer(Socket socket)
	{
		// The process id, the user id and the group id, 32 bits each.
		Span<byte> credentials = stackalloc byte[3 * sizeof(uint)];
		int length = socket.GetRawSocketOption(SOL_SOCKET, SO_PEERCRED, credentials);
		uint user = MemoryMarshal.Read<uint>(credentials[sizeof(uint)..]);

		if (length != credentials.Length || (user != 0 && user != GetEffectiveUserId()))
		{
			throw new IOException("The socket of the agent belongs to another user.");
		}
	}

	[LibraryImport("libc", EntryPoint = "geteuid")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial uint GetEffectiveUserId();
}
