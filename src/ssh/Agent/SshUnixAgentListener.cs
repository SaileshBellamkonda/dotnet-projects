// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// An agent endpoint on a Unix domain socket that only its owner can reach.
/// </summary>
/// <remarks>
/// <para>
/// The listener makes a directory of its own with mode 0700 and the socket in it with mode 0600. Disposing it removes
/// both.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 6 and 10.
/// </para>
/// </remarks>
[UnsupportedOSPlatform("windows")]
public sealed class SshUnixAgentListener : ISshAgentListener
{
	private const UnixFileMode DIRECTORY_MODE = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
	private const UnixFileMode SOCKET_MODE = UnixFileMode.UserRead | UnixFileMode.UserWrite;
	private const int BACKLOG = 16;

	private readonly string _directory;
	private readonly Socket _socket;
	private int _disposed;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshUnixAgentListener"/> class, which listens from then on.
	/// </summary>
	/// <param name="parentDirectory">
	/// The directory in which the listener makes its own; <see langword="null"/> for the temporary directory.
	/// </param>
	/// <param name="access">
	/// What limits the access besides the file modes, or <see langword="null"/> for nothing besides them. Every process of
	/// the owning user, and of the superuser, can then connect and ask the agent that serves the endpoint to use its keys.
	/// </param>
	/// <exception cref="IOException">
	/// Thrown when the socket cannot be made or its access cannot be limited to its owner. Nothing is then left behind.
	/// </exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever fails, nothing is left behind.")]
	public SshUnixAgentListener(string? parentDirectory = null, ISshAgentAccessControl? access = null)
	{
		string parent = parentDirectory ?? Path.GetTempPath();

		if (!System.IO.Directory.Exists(parent))
		{
			throw new DirectoryNotFoundException($"The directory '{parent}' for the agent socket does not exist.");
		}

		// A name nobody can guess, so that nobody can have made the directory before.
		_directory = Path.Combine(parent, "sshagent" + RandomNumberGenerator.GetHexString(24, lowercase: true));
		Address = Path.Combine(_directory, "agent.sock");
		_socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

		try
		{
			_ = System.IO.Directory.CreateDirectory(_directory, DIRECTORY_MODE);

			// The umask of the process can have taken bits away.
			File.SetUnixFileMode(_directory, DIRECTORY_MODE);
			access?.LimitToOwner(_directory);
			_socket.Bind(new UnixDomainSocketEndPoint(Address));

			// Nobody can connect before the socket listens, so its mode is in force from the first connection.
			File.SetUnixFileMode(Address, SOCKET_MODE);
			access?.LimitToOwner(Address);
			_socket.Listen(BACKLOG);
		}
		catch (Exception exception)
		{
			Remove();

			throw new IOException("The agent socket could not be made with access for its owner only.", exception);
		}
	}

	/// <inheritdoc/>
	public string Address { get; }

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the connection.")]
	public async ValueTask<ISshDuplex> AcceptAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

		try
		{
			Socket accepted = await _socket.AcceptAsync(cancellationToken).ConfigureAwait(false);

			return new SshAgentStream(new NetworkStream(accepted, ownsSocket: true), accepted);
		}
		catch (SocketException exception)
		{
			ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

			throw new IOException("The agent socket accepts no connection.", exception);
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 0)
		{
			Remove();
		}

		return ValueTask.CompletedTask;
	}

	private void Remove()
	{
		_socket.Dispose();

		try
		{
			if (System.IO.Directory.Exists(_directory))
			{
				File.Delete(Address);
				System.IO.Directory.Delete(_directory);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// What the system does not let go stays; only its owner can reach it.
		}
	}
}
