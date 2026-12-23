// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>What the sessions of one client connection asked to have forwarded.</summary>
/// <remarks>
/// <para>
/// An <c>x11</c> channel does not name its session: the cookie inside it does. All sessions of a connection forward one
/// display, so that it can be connected to before the program has said anything.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.3.
/// </para>
/// </remarks>
internal sealed class SshX11ClientForwarding
{
	// The key is the task that completes when the connection closes: the connection a caller holds and the one a handler
	// is given can be two objects, and both have that task.
	private static readonly ConditionalWeakTable<Task, SshX11ClientForwarding> Connections = [];

	private readonly Lock _gate = new();
	private readonly List<Asked> _asked = [];

	// The channels taken for a single connection whose program has not shown its cookie yet.
	private int _awaited;

	public static SshX11ClientForwarding Of(ISshConnection connection) =>
		Connections.GetValue(connection.Closed, static _ => new SshX11ClientForwarding());

	public static SshX11ClientForwarding? Find(ISshConnection connection) =>
		Connections.TryGetValue(connection.Closed, out SshX11ClientForwarding? forwarding) ? forwarding : null;

	/// <summary>Records what a session asks for.</summary>
	/// <exception cref="InvalidOperationException">Thrown when another session forwards another display.</exception>
	public Asked Add(ISshChannel session, ISshX11Display display, byte[] cookie, bool single)
	{
		lock (_gate)
		{
			_ = _asked.RemoveAll(static item => item.Session.Closed.IsCompleted);

			if (_asked.Exists(item => !item.Display.Equals(display)))
			{
				throw new InvalidOperationException("Another session of this connection forwards another display.");
			}

			Asked asked = new(session, display, cookie, single);
			_asked.Add(asked);

			return asked;
		}
	}

	public void Remove(Asked asked)
	{
		lock (_gate)
		{
			_ = _asked.Remove(asked);
		}
	}

	/// <summary>Takes a channel from the server, or returns <see langword="null"/> when no session asks for one.</summary>
	public Admission? Admit()
	{
		lock (_gate)
		{
			Asked[] open = [.. _asked.Where(static item => !item.Session.Closed.IsCompleted)];

			if (Array.Exists(open, static item => !item.Single))
			{
				return new Admission(this, open[0].Display, single: false);
			}

			// Each session with a single connection has room for one channel, taken before its cookie is seen.
			if (open.Count(static item => !item.Served) <= _awaited)
			{
				return null;
			}

			_awaited++;

			return new Admission(this, open[0].Display, single: true);
		}
	}

	/// <summary>
	/// Finds the session whose cookie the program showed and counts the program as served. A session with a single
	/// connection that has had it is not found again.
	/// </summary>
	public bool TryServe(ReadOnlySpan<byte> protocolName, ReadOnlySpan<byte> protocolData)
	{
		lock (_gate)
		{
			foreach (Asked item in _asked)
			{
				if (!item.Session.Closed.IsCompleted
					&& protocolName.SequenceEqual(Encoding.ASCII.GetBytes(item.Display.AuthenticationProtocol))
					&& CryptographicOperations.FixedTimeEquals(protocolData, item.Cookie))
				{
					if (item.Single && item.Served)
					{
						return false;
					}

					item.Served = true;

					return true;
				}
			}

			return false;
		}
	}

	internal sealed class Asked(ISshChannel session, ISshX11Display display, byte[] cookie, bool single)
	{
		public ISshChannel Session => session;

		public ISshX11Display Display => display;

		/// <summary>Gets the substitute cookie the server was given.</summary>
		public byte[] Cookie => cookie;

		public bool Single => single;

		public bool Served { get; set; }
	}

	internal sealed class Admission(SshX11ClientForwarding forwarding, ISshX11Display display, bool single) : IDisposable
	{
		private int _ended;

		public ISshX11Display Display => display;

		public void Dispose()
		{
			if (single && Interlocked.Exchange(ref _ended, 1) == 0)
			{
				lock (forwarding._gate)
				{
					forwarding._awaited--;
				}
			}
		}
	}
}
