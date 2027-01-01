// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;

namespace GoldBull.NetTiller.TestKit.Fixtures;

internal sealed partial class ScriptedSshServer
{
	/// <summary>The channels one connection carries now, for <see cref="ScriptedServerOptions.MaxChannelsPerConnection"/>.</summary>
	internal sealed class ChannelCount
	{
		private readonly Lock _gate = new();

		private readonly List<GoldBull.Ssh.Channels.ISshChannel> _open = [];

		// A channel counts until both ends have closed it, which the library has settled before it takes the client's next message.
		internal bool TryOpen(GoldBull.Ssh.Channels.ISshChannel channel, int limit)
		{
			lock (_gate)
			{
				_ = _open.RemoveAll(static open => open.Closed.IsCompleted);
				if (_open.Count >= limit)
				{
					return false;
				}

				_open.Add(channel);
				return true;
			}
		}
	}

	/// <summary>
	/// What the clients of one server sent, recorded passively (see <see cref="StartRecording"/>): the connections, the requests of each channel (pseudo-terminal, shell, exec) and the raw
	/// bytes each channel received.
	/// </summary>
	/// <remarks>
	/// The log keeps bytes, not decoded text, and no packet boundaries: the bytes of a channel are the concatenation of its channel-data packets, so a reader that decodes the whole
	/// stream once gets the same text however TCP and the client library cut the stream into packets. Every member is thread-safe.
	/// </remarks>
	internal sealed class ReceivedLog
	{
		private readonly Lock _gate = new();

		private readonly List<int> _connections = [];

		private readonly Dictionary<Session, ChannelEntry> _channels = [];

		/// <summary>Takes a copy of what was recorded so far, in a stable order.</summary>
		/// <returns>The connections in the order they were accepted and the channels ordered by connection, then by the order in which the channels opened.</returns>
		public ReceivedSnapshot Snapshot()
		{
			lock (_gate)
			{
				return new ReceivedSnapshot(
					[.. _connections],
					[.. _channels.Values
						.OrderBy(static entry => entry.Connection)
						.ThenBy(static entry => entry.Order)
						.Select(static entry => entry.ToChannel())]);
			}
		}

		internal void Connected(int connection)
		{
			lock (_gate)
			{
				_connections.Add(connection);
			}
		}

		internal void Request(Session channel, string request)
		{
			lock (_gate)
			{
				Entry(channel).Requests.Add(request);
			}
		}

		internal void Data(Session channel, ReadOnlySpan<byte> data)
		{
			lock (_gate)
			{
				Entry(channel).Data.AddRange(data);
			}
		}

		private ChannelEntry Entry(Session channel)
		{
			if (!_channels.TryGetValue(channel, out ChannelEntry? entry))
			{
				_channels[channel] = entry = new ChannelEntry(channel.Connection.Position, channel.Order);
			}

			return entry;
		}

		private sealed class ChannelEntry(int connection, long order)
		{
			internal int Connection { get; } = connection;

			internal long Order { get; } = order;

			internal List<string> Requests { get; } = [];

			internal List<byte> Data { get; } = [];

			internal ReceivedChannel ToChannel() => new(Connection, [.. Requests], Data.ToArray());
		}
	}

	/// <summary>A copy of a <see cref="ReceivedLog"/>.</summary>
	/// <param name="Connections">The positions of the connections the server accepted (1-based, in accept order).</param>
	/// <param name="Channels">The channels the clients opened.</param>
	internal sealed record ReceivedSnapshot(IReadOnlyList<int> Connections, IReadOnlyList<ReceivedChannel> Channels);

	/// <summary>One channel a client opened, as the server saw it.</summary>
	/// <param name="Connection">The position of the connection that carries the channel.</param>
	/// <param name="Requests">The requests in arrival order: <c>pty &lt;terminal&gt; &lt;columns&gt;x&lt;rows&gt;</c>, <c>shell</c>, <c>exec &lt;command line&gt;</c>.</param>
	/// <param name="Data">The bytes the client sent on the channel (channel data only), in order.</param>
	internal sealed record ReceivedChannel(int Connection, IReadOnlyList<string> Requests, ReadOnlyMemory<byte> Data);
}
