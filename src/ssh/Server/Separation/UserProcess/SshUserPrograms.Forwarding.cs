// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

// Sockets of the connection, which the process of the account connects and listens on. The server has judged what it
// asks for; the process is told that and nothing else, and what it answers is taken as hostile. Every identifier is
// issued here. Specification: RFC 4254 sections 7.1 and 7.2.
internal sealed partial class SshUserPrograms
{
	// How long the process has to say that it listens, or that a listener is gone.
	private static readonly TimeSpan ListenTime = TimeSpan.FromSeconds(30);

	private readonly ConcurrentDictionary<uint, TaskCompletionSource<byte[]>> _opening = new();
	private readonly ConcurrentDictionary<uint, SshUserStreamEnd> _sockets = new();
	private uint _socketIds;

	/// <summary>Gets a connector that has the process of the account connect.</summary>
	/// <param name="protocolName">The name of the forwarding protocol, whose registered connector the process uses.</param>
	public ISshForwardingConnector Connector(string protocolName) => new AccountConnector(this, protocolName);

	/// <summary>Gets a listener factory that has the process of the account listen.</summary>
	/// <param name="protocolName">The name of the forwarding protocol, whose registered factory the process uses.</param>
	/// <param name="isAnswer">
	/// What says whether the binding the process answers with can be that of the one asked;
	/// <see langword="null"/> for <see cref="IsAsAsked"/>.
	/// </param>
	public ISshForwardingListenerFactory ListenerFactory(string protocolName, Func<SshForwardingEndpoint, bool>? isAnswer = null) =>
		new AccountListenerFactory(this, protocolName, isAnswer);

	/// <summary>Says whether a listener on a port was made where it was asked: the process of the account is not trusted.</summary>
	public static bool IsAsAsked(SshForwardingEndpoint asked, SshForwardingEndpoint answered) =>
		answered.Address == asked.Address
			&& (asked.Port == 0 ? answered.Port is > 0 and <= ushort.MaxValue : answered.Port == asked.Port);

	/// <summary>Says whether an originator the process names is nothing, or an address and a port.</summary>
	public static bool IsOriginator(string address, int port) =>
		port is >= 0 and <= ushort.MaxValue && (address.Length == 0 || (address.Length <= 64 && IPAddress.TryParse(address, out _)));

	/// <summary>Has the process of the account write the X authority file of a listener.</summary>
	/// <returns>A <see cref="Task{TResult}"/> that returns the path of the file, or <see langword="null"/>.</returns>
	public async Task<string?> WriteAuthorityAsync(
		ISshForwardingListener listener,
		SshAccountDisplayAuthority authority,
		CancellationToken cancellationToken)
	{
		if (listener is not AccountListener account)
		{
			return null;
		}

		SshUserLink link = await ConnectAsync(cancellationToken).ConfigureAwait(false);
		uint id = Interlocked.Increment(ref _socketIds);
		IReadOnlyList<string> names = authority.Names(listener.Binding);
		using CancellationTokenSource bound = new(ListenTime);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(bound.Token, cancellationToken);
		(bool done, string path, _) = await OpenSocketAsync(
			link,
			SshUserFrame.Authority,
			id,
			writer =>
			{
				writer.Write(account.Id);
				writer.Write(authority.Program ?? "");
				writer.Write(authority.Protocol);
				writer.Write(Convert.ToHexStringLower(authority.Cookie.Span));
				writer.Write(names.Count);

				foreach (string name in names)
				{
					writer.Write(name);
				}
			},
			either.Token).ConfigureAwait(false);

		// It goes into the variables of the programs.
		return done && path.Length <= 1024 && !path.Any(char.IsControl) && Path.IsPathFullyQualified(path) && Path.GetFullPath(path) == path
			? path
			: null;
	}

	// Whether the frame is of a socket. One of an identifier that was never issued ends the process.
	private bool TakeSocket(SshUserFrame kind, uint id, byte[] fields)
	{
		if (kind is not (SshUserFrame.Opened or SshUserFrame.StreamData or SshUserFrame.StreamEnd or SshUserFrame.StreamCredit))
		{
			return false;
		}

		if (id == 0 || id > Volatile.Read(ref _socketIds))
		{
			throw SshUserLink.Malformed();
		}

		// What is on its way for one that was given up is dropped.
		if (kind == SshUserFrame.Opened)
		{
			if (_opening.TryGetValue(id, out TaskCompletionSource<byte[]>? waiting))
			{
				_ = waiting.TrySetResult(fields);
			}
		}
		else if (_sockets.TryGetValue(id, out SshUserStreamEnd? socket))
		{
			socket.Receive(kind, fields);
		}

		return true;
	}

	private void FailSockets()
	{
		foreach (TaskCompletionSource<byte[]> waiting in _opening.Values)
		{
			_ = waiting.TrySetException(Gone());
		}

		foreach (SshUserStreamEnd socket in _sockets.Values)
		{
			socket.Fail();
		}
	}

	// Sends a request and waits for what the process says of it.
	private async Task<(bool Done, string Address, int Port)> OpenSocketAsync(
		SshUserLink link,
		SshUserFrame kind,
		uint id,
		Action<BinaryWriter> fields,
		CancellationToken cancellationToken)
	{
		TaskCompletionSource<byte[]> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_opening[id] = answer;

		try
		{
			if (_over)
			{
				throw Gone();
			}

			await link.SendAsync(kind, id, fields).ConfigureAwait(false);
			byte[] result = await answer.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
			(bool done, string address, int port) = SshUserLink.Parse(result, static reader =>
				(reader.ReadBoolean(), reader.ReadString(), reader.ReadInt32()));

			return port is >= 0 and <= ushort.MaxValue && address.Length <= 4096
				? (done, address, port)
				: throw SshUserLink.Malformed();
		}
		finally
		{
			_ = _opening.TryRemove(id, out _);
		}
	}

	private async ValueTask CloseSocketAsync(SshUserLink link, SshUserFrame kind, uint id)
	{
		if (_sockets.TryRemove(id, out SshUserStreamEnd? socket))
		{
			await socket.DisposeAsync().ConfigureAwait(false);
		}

		try
		{
			await link.SendAsync(kind, id).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			// A process that is gone holds nothing.
		}
	}

	private sealed class AccountConnector(SshUserPrograms owner, string protocolName) : ISshForwardingConnector
	{
		public string ProtocolName => protocolName;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection that is returned owns it.")]
		public async ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default)
		{
			SshUserLink link = await owner.ConnectAsync(cancellationToken).ConfigureAwait(false);
			uint id = Interlocked.Increment(ref owner._socketIds);
			SshUserStreamEnd end = new(link, id);
			owner._sockets[id] = end;
			bool open = false;

			try
			{
				(open, _, _) = await owner.OpenSocketAsync(
					link,
					SshUserFrame.Connect,
					id,
					writer =>
					{
						writer.Write(protocolName);
						writer.Write(target.Address);
						writer.Write(target.Port);
					},
					cancellationToken).ConfigureAwait(false);

				return open ? new AccountConnection(owner, link, id, end, originator: null) : throw new IOException("The target was not reached.");
			}
			finally
			{
				if (!open)
				{
					await owner.CloseSocketAsync(link, SshUserFrame.StreamClose, id).ConfigureAwait(false);
				}
			}
		}
	}

	private sealed class AccountConnection(
		SshUserPrograms owner,
		SshUserLink link,
		uint id,
		SshUserStreamEnd end,
		SshForwardingEndpoint? originator) : ISshForwardedConnection
	{
		public Stream Stream => end;

		public SshForwardingEndpoint? Originator => originator;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => end.CompleteWritesAsync();

		public ValueTask DisposeAsync() => owner.CloseSocketAsync(link, SshUserFrame.StreamClose, id);
	}

	private sealed class AccountListenerFactory(SshUserPrograms owner, string protocolName, Func<SshForwardingEndpoint, bool>? isAnswer)
		: ISshForwardingListenerFactory
	{
		public string ProtocolName => protocolName;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the listener.")]
		public async ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
		{
			SshUserLink link = await owner.ConnectAsync(cancellationToken).ConfigureAwait(false);
			uint id = Interlocked.Increment(ref owner._socketIds);
			bool listening = false;

			try
			{
				using CancellationTokenSource bound = new(ListenTime);
				using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(bound.Token, cancellationToken);
				(bool done, string address, int port) = await owner.OpenSocketAsync(
					link,
					SshUserFrame.Listen,
					id,
					writer =>
					{
						writer.Write(protocolName);
						writer.Write(binding.Address);
						writer.Write(binding.Port);
					},
					either.Token).ConfigureAwait(false);
				SshForwardingEndpoint answered = new(address, port);
				listening = done && (isAnswer?.Invoke(answered) ?? IsAsAsked(binding, answered));

				return listening
					? new AccountListener(owner, link, id, answered)
					: throw new IOException("The process of the account does not listen there.");
			}
			finally
			{
				if (!listening)
				{
					await owner.CloseSocketAsync(link, SshUserFrame.Unlisten, id).ConfigureAwait(false);
				}
			}
		}
	}

	private sealed class AccountListener(SshUserPrograms owner, SshUserLink link, uint id, SshForwardingEndpoint binding) : ISshForwardingListener
	{
		private int _closed;

		public uint Id => id;

		public SshForwardingEndpoint Binding => binding;

		// One accept at a time is asked for, so that the process queues nothing here.
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection that is returned owns it.")]
		public async ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default)
		{
			ObjectDisposedException.ThrowIf(Volatile.Read(ref _closed) != 0, this);
			uint accepted = Interlocked.Increment(ref owner._socketIds);
			SshUserStreamEnd end = new(link, accepted);
			owner._sockets[accepted] = end;
			bool open = false;

			try
			{
				(open, string address, int port) = await owner.OpenSocketAsync(
					link,
					SshUserFrame.Accept,
					accepted,
					writer => writer.Write(id),
					cancellationToken).ConfigureAwait(false);
				open = open && IsOriginator(address, port);

				return open
					? new AccountConnection(
						owner,
						link,
						accepted,
						end,
						address.Length == 0 ? null : new SshForwardingEndpoint(address, port))
					: throw new IOException("The listener of the process of the account accepts no more.");
			}
			finally
			{
				if (!open)
				{
					await owner.CloseSocketAsync(link, SshUserFrame.StreamClose, accepted).ConfigureAwait(false);
				}
			}
		}

		public ValueTask DisposeAsync() =>
			Interlocked.Exchange(ref _closed, 1) == 0
				? owner.CloseSocketAsync(link, SshUserFrame.Unlisten, id)
				: ValueTask.CompletedTask;
	}
}
