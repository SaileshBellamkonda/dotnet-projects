// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The base of an in-memory test device that counts what reaches it, so that "nothing was sent" is an assertion and never an inference. It is safe to use from several threads.
/// </summary>
public abstract class LoopbackDeviceBase
{
	private readonly Lock _state = new();

	private readonly List<string> _requests = [];

	private long _bytes;

	private int _connections;

	/// <summary>Gets the number of bytes of the requests that reached the device, in UTF-8.</summary>
	public long BytesReceived
	{
		get
		{
			lock (_state)
			{
				return _bytes;
			}
		}
	}

	/// <summary>Gets the number of requests that reached the device.</summary>
	public int RequestsSeen
	{
		get
		{
			lock (_state)
			{
				return _requests.Count;
			}
		}
	}

	/// <summary>Gets the number of connections that were opened to the device.</summary>
	public int ConnectionsOpened => Volatile.Read(ref _connections);

	/// <summary>Gets a copy of the requests, in the order they arrived.</summary>
	public IReadOnlyList<string> Requests
	{
		get
		{
			lock (_state)
			{
				return [.. _requests];
			}
		}
	}

	/// <summary>Counts a connection.</summary>
	protected void NoteConnection() => Interlocked.Increment(ref _connections);

	/// <summary>Counts a request.</summary>
	/// <param name="request">The request as the device received it.</param>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	protected void NoteRequest(string request)
	{
		ArgumentNullException.ThrowIfNull(request);

		lock (_state)
		{
			_requests.Add(request);
			_bytes += Encoding.UTF8.GetByteCount(request);
		}
	}
}
