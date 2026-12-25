// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Broker;

/// <summary>
/// The endpoint as a Unix domain socket, with the rules of its files. unix(7) of the Linux manual pages describes the
/// socket.
/// </summary>
/// <remarks>Specification: none (GoldBull design); <c>docs/dev/ssh/broker.md</c>.</remarks>
[SupportedOSPlatform("linux")]
internal static class SshBrokerUnixEndpoint
{
	private const UnixFileMode FOLDER_RIGHTS = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
	private const UnixFileMode FILE_RIGHTS = UnixFileMode.UserRead | UnixFileMode.UserWrite;
	private const UnixFileMode OTHERS_WRITE = UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;
	private const int MOST_LINKS = 32;

	/// <summary>Gets the endpoint of the current user, under the runtime directory or else the home directory.</summary>
	public static string DefaultPath() =>
		Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is string runtime
			? Path.Combine(Absolute(runtime), "goldbull-ssh", "broker.sock")
			: Path.Combine(Absolute(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), ".goldbull-ssh", Environment.MachineName, "broker.sock");

	/// <summary>Takes the name: creates the folder, takes the lock, removes a stale socket and listens.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The listener owns the socket and the lock; both are disposed on failure.")]
	public static async ValueTask<SshBrokerUnixListener> ListenAsync(string path, ISshBrokerIdentityCheck check, CancellationToken cancellationToken)
	{
		UnixDomainSocketEndPoint endpoint = Validate(path);
		string folder = Path.GetDirectoryName(path)!;

		try
		{
			Directory.CreateDirectory(folder, FOLDER_RIGHTS);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw new SshBrokerException("The folder of the endpoint cannot be made.", exception);
		}

		// Checked like a folder that was there before, as another process may have made it meanwhile.
		RequireFolders(folder);
		SafeFileHandle held = SshBrokerNative.Lock(path + ".lock");
		Socket? socket = null;

		try
		{
			await RemoveStaleAsync(path, endpoint, check, cancellationToken).ConfigureAwait(false);
			socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
			socket.Bind(endpoint);

			// Nobody can connect before the socket listens, so its mode holds from the first connection.
			File.SetUnixFileMode(path, FILE_RIGHTS);
			socket.Listen(SshBrokerProtocol.MAXIMUM_CLIENTS);

			return new SshBrokerUnixListener(socket, held);
		}
		catch (Exception exception)
		{
			socket?.Dispose();
			held.Dispose();

			if (exception is SocketException or IOException or UnauthorizedAccessException)
			{
				throw new SshBrokerException("The endpoint cannot be made.", exception);
			}

			throw;
		}
	}

	/// <summary>Connects to a socket whose files are the current user's alone.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stream owns the socket; disposed on failure.")]
	public static async ValueTask<Stream> ConnectAsync(string path, ISshBrokerIdentityCheck check, CancellationToken cancellationToken)
	{
		UnixDomainSocketEndPoint endpoint = Validate(path);
		RequireFolders(Path.GetDirectoryName(path)!);

		if (SshBrokerNative.Status(path) is not SshBrokerFileStatus file)
		{
			throw new SshBrokerException("No broker answers: there is no endpoint.");
		}

		if (!file.IsSocket || file.User != SshBrokerNative.EffectiveUser() || file.Rights != FILE_RIGHTS)
		{
			throw new SshBrokerException("The endpoint is not a socket of the current user alone.");
		}

		if (!await IsOwnAsync(path, check, cancellationToken).ConfigureAwait(false))
		{
			throw new SshBrokerException("The endpoint is not the current user's.");
		}

		Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

		try
		{
			using CancellationTokenSource limit = new(SshBrokerProtocol.ConnectTime);
			using CancellationTokenSource both = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
			await socket.ConnectAsync(endpoint, both.Token).ConfigureAwait(false);

			return new NetworkStream(socket, ownsSocket: true);
		}
		catch (Exception exception)
		{
			socket.Dispose();
			cancellationToken.ThrowIfCancellationRequested();

			throw new SshBrokerException("No broker answers at the endpoint.", exception);
		}
	}

	// An absolute path without "." and "..", which the system would resolve after links, and short enough for a socket.
	private static UnixDomainSocketEndPoint Validate(string path)
	{
		SshBrokerNative.DemandSupport();
		string[] parts = Absolute(path).Split('/');

		if (parts[^1].Length == 0 || path.Contains('\0', StringComparison.Ordinal) || parts.Any(static part => part is "." or ".."))
		{
			throw new SshBrokerException("The endpoint is not a plain path.");
		}

		try
		{
			return new UnixDomainSocketEndPoint(path);
		}
		catch (ArgumentException exception)
		{
			throw new SshBrokerException("The path of the endpoint is too long for a socket.", exception);
		}
	}

	private static string Absolute(string path) =>
		path.StartsWith('/') ? path : throw new SshBrokerException("The path of the endpoint is not absolute.");

	/// <summary>
	/// Requires the folder of the socket to be the user's alone, and every folder above it to be the user's or root's and
	/// not writable by others. A link higher up is followed, and the folders it leads to are checked the same way.
	/// </summary>
	private static void RequireFolders(string folder)
	{
		uint user = SshBrokerNative.EffectiveUser();
		LinkedList<string> left = new(folder.Split('/', StringSplitOptions.RemoveEmptyEntries));
		string current = "/";
		int links = 0;
		RequireAbove(SshBrokerNative.Status(current), user);

		while (left.First is LinkedListNode<string> node)
		{
			left.RemoveFirst();

			if (node.Value is "." or "..")
			{
				// Only from the target of a link. The folder above was checked on the way down.
				current = node.Value == "." ? current : Path.GetDirectoryName(current) ?? current;

				continue;
			}

			string next = Path.Combine(current, node.Value);
			SshBrokerFileStatus status = SshBrokerNative.Status(next) ?? throw new SshBrokerException("A folder of the endpoint does not exist.");
			bool own = left.Count == 0;

			if (status.IsLink)
			{
				if (own || ++links > MOST_LINKS || new FileInfo(next).LinkTarget is not string target)
				{
					throw new SshBrokerException("The folder of the endpoint is a link.");
				}

				current = target.StartsWith('/') ? "/" : current;
				string[] parts = target.Split('/', StringSplitOptions.RemoveEmptyEntries);

				for (int index = parts.Length - 1; index >= 0; index--)
				{
					left.AddFirst(parts[index]);
				}

				continue;
			}

			if (!own)
			{
				RequireAbove(status, user);
			}
			else if (!status.IsFolder || status.User != user || status.Rights != FOLDER_RIGHTS)
			{
				throw new SshBrokerException("The folder of the endpoint is not the current user's alone.");
			}

			current = next;
		}
	}

	private static void RequireAbove(SshBrokerFileStatus? status, uint user)
	{
		if (status is not SshBrokerFileStatus folder || !folder.IsFolder || (folder.User != user && folder.User != 0) || (folder.Rights & OTHERS_WRITE) != 0)
		{
			throw new SshBrokerException("A folder above the endpoint can be changed by another user.");
		}
	}

	// Only a socket of the user that nothing answers on is removed, and only by the holder of the lock.
	private static async ValueTask RemoveStaleAsync(
		string path,
		UnixDomainSocketEndPoint endpoint,
		ISshBrokerIdentityCheck check,
		CancellationToken cancellationToken)
	{
		if (SshBrokerNative.Status(path) is not SshBrokerFileStatus file)
		{
			return;
		}

		if (!file.IsSocket || file.User != SshBrokerNative.EffectiveUser() || !await IsOwnAsync(path, check, cancellationToken).ConfigureAwait(false))
		{
			throw new SshBrokerException("The name of the endpoint is taken by something that is not a socket of the current user.");
		}

		using Socket probe = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
		using CancellationTokenSource limit = new(SshBrokerProtocol.ConnectTime);
		using CancellationTokenSource both = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);

		try
		{
			await probe.ConnectAsync(endpoint, both.Token).ConfigureAwait(false);
		}
		catch (SocketException exception) when (exception.SocketErrorCode == SocketError.ConnectionRefused)
		{
			File.Delete(path);

			return;
		}
		catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
		{
			throw new SshBrokerException("It cannot be told whether something answers at the endpoint.", exception);
		}

		throw new SshBrokerException("Something answers at the endpoint.");
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A check that fails is a refusal.")]
	private static async ValueTask<bool> IsOwnAsync(string path, ISshBrokerIdentityCheck check, CancellationToken cancellationToken)
	{
		try
		{
			return await check.IsOwnEndpointAsync(path, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception) when (!cancellationToken.IsCancellationRequested)
		{
			return false;
		}
	}
}

/// <summary>The listening socket and the lock that keeps its name.</summary>
[SupportedOSPlatform("linux")]
internal sealed class SshBrokerUnixListener(Socket socket, SafeFileHandle held) : ISshBrokerListener
{
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the stream, which owns the socket.")]
	public async ValueTask<Stream> AcceptAsync(CancellationToken cancellationToken) =>
		new NetworkStream(await socket.AcceptAsync(cancellationToken).ConfigureAwait(false), ownsSocket: true);

	public ValueTask DisposeAsync()
	{
		// .NET removes the file of the socket it bound, while the lock is still held. The lock file stays.
		socket.Dispose();
		held.Dispose();

		return ValueTask.CompletedTask;
	}
}
