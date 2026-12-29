// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>
/// A NETCONF server in memory, written from the specification text. It shares no class with the client, so that a mistake of both cannot pass a test.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 6241 and RFC 6242.</para>
/// <para>
/// Not modelled: a data model (an entry of a list is known by its <c>name</c> leaf, else the first element of its name is meant; leaf-lists and key order are unknown), the <c>:url</c> capability, notifications,
/// with-defaults, access control, partial locks, XPath beyond version 1.0 and mixed content in subtree filters.
/// </para>
/// <para>
/// Readings where the text is silent: a candidate with changes is refused a lock with <c>lock-denied</c> and the session id 0; an unlock that cannot be done is <c>operation-failed</c>; only the issuing session confirms or
/// cancels a confirmed commit without <c>persist</c> (another one gets <c>operation-failed</c>); a revert resets the candidate with the running configuration.
/// </para>
/// </remarks>
internal sealed class NetConfLoopbackServer : LoopbackDeviceBase
{
	private const string BASE_PREFIX = "urn:ietf:params:netconf:base:";

	private const string CAPABILITY_PREFIX = "urn:ietf:params:netconf:capability:";

	private static readonly string[] _defaultCapabilities =
		["base:1.0", "base:1.1", "candidate:1.0", "confirmed-commit:1.1", "rollback-on-error:1.0", "validate:1.1", "startup:1.0", "xpath:1.0", "writable-running:1.0"];

	private readonly List<NetConfServerMessage> _log = [];

	private readonly Dictionary<uint, NetConfServerSession> _sessions = [];

	private uint _lastSession;

	/// <summary>Creates a server with the capabilities given.</summary>
	/// <param name="clock">The clock of the confirmed commit, or <see langword="null"/> for the system clock.</param>
	/// <param name="capabilities">The capabilities by their short names, such as <c>base:1.1</c> or <c>candidate:1.0</c>; none for all that the server models.</param>
	public NetConfLoopbackServer(TimeProvider? clock = null, params string[] capabilities)
	{
		Clock = clock ?? TimeProvider.System;
		Capabilities = [.. (capabilities.Length == 0 ? _defaultCapabilities : capabilities).Distinct(StringComparer.Ordinal).Select(Uri)];
		Locks = new();
		Datastores = new();
		ConfirmedCommit = new(this);
	}

	/// <summary>Gets the lock under which every operation of every session runs.</summary>
	public Lock Gate { get; } = new();

	public TimeProvider Clock { get; }

	public IReadOnlyList<string> Capabilities { get; }

	public NetConfServerDatastore Datastores { get; }

	public NetConfServerLocks Locks { get; }

	public NetConfServerConfirmedCommit ConfirmedCommit { get; }

	public NetConfServerFaults Faults { get; } = new();

	/// <summary>Gets or sets the verdict of the validation: whether a configuration fails.</summary>
	public Func<XElement, bool> RejectsConfig { get; set; } = static _ => false;

	/// <summary>Gets or sets the faults of the channel that a connector gives the pair of a session.</summary>
	public ChannelFaultPlan ChannelFaults { get; set; } = ChannelFaultPlan.Empty;

	/// <summary>Gets or sets the size of the data of <see cref="NetConfServerFault.OversizedReply"/>.</summary>
	public int OversizedReplyBytes { get; set; } = 16 * 1024 * 1024;

	public IReadOnlyList<NetConfServerMessage> Log
	{
		get
		{
			lock (_log)
			{
				return [.. _log];
			}
		}
	}

	public bool Has(string capability) => Capabilities.Contains(Uri(capability), StringComparer.Ordinal);

	public void Inject(NetConfServerFault fault) => Faults.Add(fault);

	/// <summary>Replaces what the server answers to an operation from now on.</summary>
	/// <param name="operation">The local name of the operation.</param>
	/// <param name="content">The one element inside <c>rpc-reply</c>.</param>
	public void SetReply(string operation, string content) => Faults.Replies[operation] = XElement.Parse(content);

	/// <summary>Serves one session over the stream of the server end until the session ends.</summary>
	/// <param name="stream">The stream of the server end; it is disposed when the session ends.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that ends with the session.</returns>
	public async Task ServeAsync(Stream stream, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(stream);
		NoteConnection();

		using NetConfServerSession session = Open(stream);
		try
		{
			await session.RunAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			End(session.Id);
			await stream.DisposeAsync().ConfigureAwait(false);
		}
	}

	private NetConfServerSession Open(Stream stream)
	{
		lock (Gate)
		{
			NetConfServerSession session = new(this, ++_lastSession, stream);
			_sessions.Add(session.Id, session);
			return session;
		}
	}

	/// <summary>Ends a session: releases its locks and ends what hangs on it. Ending it again does nothing.</summary>
	/// <param name="id">The session id.</param>
	/// <returns>Whether there was such a session.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "ServeAsync disposes the session that it opened.")]
	public bool End(uint id)
	{
		lock (Gate)
		{
			if (!_sessions.Remove(id, out NetConfServerSession? session))
			{
				return false;
			}

			ConfirmedCommit.SessionEnded(id);
			foreach (string datastore in Locks.ReleaseAll(id))
			{
				Datastores.LockReleased(datastore);
			}

			session.Abort();
			return true;
		}
	}

	public void Received(uint session, string text, bool request)
	{
		if (request)
		{
			NoteRequest(text);
		}

		Record(new(session, FromClient: true, text));
	}

	public void Record(NetConfServerMessage message)
	{
		lock (_log)
		{
			_log.Add(message);
		}
	}

	private static string Uri(string name) => name.StartsWith("base:", StringComparison.Ordinal) ? BASE_PREFIX + name["base:".Length..] : CAPABILITY_PREFIX + name;
}
