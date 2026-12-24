// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Threading.Channels;

namespace GoldBull.Ssh.Testing;

/// <summary>
/// Joins a client and a server of the libraries in memory: the client connects through it and the server listens on it.
/// </summary>
/// <remarks>
/// <para>
/// An application under test registers the network as the client's carrier connector and as the server's listener.
/// The address a client asks for is not looked at.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshTestNetwork : ISshCarrierConnector, ISshServerListenerFactory, IAsyncDisposable
{
	private readonly Lock _gate = new();
	private readonly List<SshTestLink> _links = [];
	private readonly Channel<ISshCarrier> _waiting = Channel.CreateUnbounded<ISshCarrier>();
	private readonly SshTestLinkOptions? _options;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="SshTestNetwork"/> class.</summary>
	/// <param name="options">How each connection treats the bytes; <see langword="null"/> for the defaults.</param>
	public SshTestNetwork(SshTestLinkOptions? options = null) => _options = options;

	/// <summary>Gets the connections made so far.</summary>
	/// <value>A copy, in the order they were made.</value>
	public IReadOnlyList<SshTestLink> Links
	{
		get
		{
			lock (_gate)
			{
				return [.. _links];
			}
		}
	}

	/// <inheritdoc />
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		if (cancellationToken.IsCancellationRequested)
		{
			return ValueTask.FromCanceled<ISshCarrier>(cancellationToken);
		}

		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);

			SshTestLink link = new(_options, target);
			_links.Add(link);

			// It waits for a listener to take it, also for one that is not listening yet.
			_ = _waiting.Writer.TryWrite(link.Server);

			return ValueTask.FromResult(link.Client);
		}
	}

	/// <inheritdoc />
	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default)
	{
		if (cancellationToken.IsCancellationRequested)
		{
			return ValueTask.FromCanceled<ISshServerListener>(cancellationToken);
		}

		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
		}

#pragma warning disable CA2000 // The server disposes the listener.
		return ValueTask.FromResult<ISshServerListener>(new Listener(_waiting.Reader));
#pragma warning restore CA2000
	}

	/// <summary>Closes every connection made.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	public async ValueTask DisposeAsync()
	{
		SshTestLink[] links;

		lock (_gate)
		{
			_disposed = true;
			_ = _waiting.Writer.TryComplete();
			links = [.. _links];
		}

		foreach (SshTestLink link in links)
		{
			await link.DisposeAsync().ConfigureAwait(false);
		}
	}

	private sealed class Listener(ChannelReader<ISshCarrier> waiting) : ISshServerListener
	{
		private readonly CancellationTokenSource _stopped = new();
		private int _disposed;

		public EndPoint? LocalEndPoint => null;

		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
		{
			ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(_stopped.Token, cancellationToken);

			try
			{
				return await waiting.ReadAsync(either.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				throw new ObjectDisposedException(nameof(Listener));
			}
			catch (ChannelClosedException)
			{
				throw new ObjectDisposedException(nameof(Listener));
			}
		}

		public async ValueTask DisposeAsync()
		{
			if (Interlocked.Exchange(ref _disposed, 1) == 0)
			{
				await _stopped.CancelAsync().ConfigureAwait(false);
				_stopped.Dispose();
			}
		}
	}
}
