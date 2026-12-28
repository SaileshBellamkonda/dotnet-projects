// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>The client a new Windows network process is given.</summary>
/// <param name="Socket">A connected socket, or <see langword="null"/>.</param>
/// <param name="Pipe">A pipe end that was never used by this process, or <see langword="null"/>.</param>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal readonly record struct SshWindowsClient(Socket? Socket, SafePipeHandle? Pipe);

/// <summary>The first message on the channel of a Windows network process: the client it serves.</summary>
/// <remarks>
/// <para>
/// A socket goes with <see cref="Socket.DuplicateAndClose"/>, which gives it to one process and closes it here
/// (<see href="https://learn.microsoft.com/en-us/windows/win32/winsock/shared-sockets-2">shared sockets</see>);
/// <c>DuplicateHandle</c> is not used for sockets. A pipe end goes with <c>DuplicateHandle</c>, and this process closes its
/// own. The message is the kind, the options of the socket, the length of what follows, then the protocol information of
/// the socket or the value of the handle in the new process.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class SshWindowsHandover
{
	private const int NOTHING = 0;
	private const int SOCKET = 1;
	private const int PIPE = 2;

	// More than the protocol information of a socket takes.
	private const int LONGEST = 4096;

	private const int HEAD = 3 * sizeof(int);

	/// <summary>Hands the client to a new process and tells it so.</summary>
	/// <param name="channel">The channel to the process.</param>
	/// <param name="client">The client; a socket or pipe in it is closed here.</param>
	/// <param name="process">The new process.</param>
	/// <param name="processId">Its identifier.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the operation.</returns>
	/// <exception cref="IOException">Thrown when the client cannot be handed over.</exception>
	public static async ValueTask WriteAsync(
		Stream channel,
		SshWindowsClient client,
		SafeProcessHandle process,
		int processId,
		CancellationToken cancellationToken = default)
	{
		int kind = NOTHING;
		int options = 0;
		byte[] body = [];

		if (client.Socket is { } socket)
		{
			try
			{
				SocketInformation information = socket.DuplicateAndClose(processId);
				kind = SOCKET;
				options = (int)information.Options;
				body = information.ProtocolInformation;
			}
			catch (Exception exception) when (exception is SocketException or ObjectDisposedException or InvalidOperationException)
			{
				throw new IOException("The socket could not be handed to the network process.", exception);
			}
		}
		else if (client.Pipe is { } pipe)
		{
			if (!SshWindowsSeparationNative.DuplicateHandle(
				SshWindowsSeparationNative.GetCurrentProcess(), pipe, process, out nint inChild, 0, inherit: false, SshWindowsSeparationNative.DUPLICATE_SAME_ACCESS))
			{
				int error = Marshal.GetLastPInvokeError();

				throw new IOException("The pipe could not be handed to the network process: " + Marshal.GetPInvokeErrorMessage(error), error);
			}

			pipe.Dispose();
			kind = PIPE;
			body = new byte[sizeof(long)];
			BinaryPrimitives.WriteInt64LittleEndian(body, inChild);
		}

		byte[] message = new byte[HEAD + body.Length];
		BinaryPrimitives.WriteInt32LittleEndian(message, kind);
		BinaryPrimitives.WriteInt32LittleEndian(message.AsSpan(sizeof(int)), options);
		BinaryPrimitives.WriteInt32LittleEndian(message.AsSpan(2 * sizeof(int)), body.Length);
		body.CopyTo(message, HEAD);
		await channel.WriteAsync(message, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Takes what the server handed over.</summary>
	/// <param name="channel">The channel to the server.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the socket or pipe stream, each <see langword="null"/> when there is none.</returns>
	/// <exception cref="IOException">Thrown when the message is not as written.</exception>
	public static async Task<(Socket? Socket, Stream? Pipe)> ReadAsync(Stream channel, CancellationToken cancellationToken = default)
	{
		byte[] head = new byte[HEAD];
		await channel.ReadExactlyAsync(head, cancellationToken).ConfigureAwait(false);
		int kind = BinaryPrimitives.ReadInt32LittleEndian(head);
		int options = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(sizeof(int)));
		int length = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(2 * sizeof(int)));

		if (length is < 0 or > LONGEST || kind is < NOTHING or > PIPE || (kind == PIPE && length != sizeof(long)))
		{
			throw new IOException("The handover to a network process is not as written.");
		}

		byte[] body = new byte[length];
		await channel.ReadExactlyAsync(body, cancellationToken).ConfigureAwait(false);

		try
		{
			return kind switch
			{
				SOCKET => (new Socket(new SocketInformation { Options = (SocketInformationOptions)options, ProtocolInformation = body }), null),
				PIPE => (null, OpenPipeStream((nint)BinaryPrimitives.ReadInt64LittleEndian(body))),
				_ => (null, null),
			};
		}
		catch (Exception exception) when (exception is SocketException or ArgumentException or InvalidOperationException)
		{
			throw new IOException("What the server handed over could not be taken.", exception);
		}
	}

	/// <summary>Wraps an inherited or handed over pipe end.</summary>
	/// <param name="handle">The value of the handle.</param>
	/// <returns>An asynchronous stream that owns the handle.</returns>
	/// <exception cref="IOException">Thrown when the handle is not a pipe.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned stream owns the handle.")]
	public static Stream OpenPipeStream(nint handle)
	{
		SafePipeHandle pipe = new(handle, ownsHandle: true);

		try
		{
			return new NamedPipeClientStream(PipeDirection.InOut, isAsync: true, isConnected: true, pipe);
		}
		catch (Exception exception)
		{
			pipe.Dispose();

			throw new IOException("An inherited handle is not the pipe that was expected.", exception);
		}
	}
}
