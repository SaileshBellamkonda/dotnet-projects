// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Server.Separation.FrontEnd;

/// <summary>A connection a front end opened on the feed. Its client has no address the server knows.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshFrontEndCarrier : ISshSocketCarrier, ISshFrontEndCarrier
{
	private readonly NetworkStream _stream;
	private readonly uint _frontEnd;
	private Action? _closed;

	/// <summary>Initializes a new instance of the <see cref="SshFrontEndCarrier"/> class.</summary>
	/// <param name="socket">The accepted socket, which this owns.</param>
	/// <param name="frontEnd">The user id of the front end.</param>
	/// <param name="closed">Called once, when the carrier is disposed.</param>
	public SshFrontEndCarrier(Socket socket, uint frontEnd, Action closed)
	{
		Socket = socket;
		_stream = new NetworkStream(socket, ownsSocket: true);
		_frontEnd = frontEnd;
		_closed = closed;
	}

	public Socket Socket { get; }

	/// <summary>Gets the user id of the front end, which the system says.</summary>
	public string FrontEndUser => _frontEnd.ToString(CultureInfo.InvariantCulture);

	public Stream Stream => _stream;

	public EndPoint? RemoteEndPoint => null;

	public EndPoint? LocalEndPoint => null;

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Socket.Shutdown(SocketShutdown.Send);

		return ValueTask.CompletedTask;
	}

	public async ValueTask DisposeAsync()
	{
		await _stream.DisposeAsync().ConfigureAwait(false);
		Interlocked.Exchange(ref _closed, value: null)?.Invoke();
	}
}
