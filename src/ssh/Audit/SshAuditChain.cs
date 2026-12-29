// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Audit;

/// <summary>
/// Numbers events and links each to the one before it, so that a change or a removal shows.
/// </summary>
/// <remarks>
/// <para>
/// The digest of an event is SHA-256 over its canonical encoding followed by the digest of the event before, which is
/// empty for the first. The canonical encoding is, in the data types of the SSH protocol:
/// </para>
/// <list type="number">
/// <item><description><c>uint64</c> sequence number;</description></item>
/// <item><description><c>string</c> type;</description></item>
/// <item><description><c>string</c> time in UTC as <c>yyyy-MM-ddTHH:mm:ss.fffffffZ</c>;</description></item>
/// <item><description><c>byte</c> outcome;</description></item>
/// <item><description>
/// for connection identifier, user name, remote end point, local end point, method, key fingerprint, action and target,
/// in that order: <c>boolean</c> present and, when present, <c>string</c> value, an end point as the text its
/// <c>ToString</c> gives;
/// </description></item>
/// <item><description>
/// <c>boolean</c> algorithms present and, when present, <c>string</c> key exchange, <c>string</c> host key,
/// <c>string</c> cipher client to server, <c>string</c> cipher server to client, the two MAC names each as
/// <c>boolean</c> present and <c>string</c>, <c>string</c> compression client to server and <c>string</c> compression
/// server to client;
/// </description></item>
/// <item><description><c>boolean</c> disconnect reason present and, when present, <c>uint32</c> code;</description></item>
/// <item><description>
/// <c>uint32</c> number of properties and, in ordinal order of the names, <c>string</c> name and <c>string</c> value.
/// </description></item>
/// </list>
/// <para>
/// An instance is safe to call from several threads at once, and every event gets a predecessor of its own.
/// </para>
/// <para>
/// A check of stored events shows that one was changed, removed, moved or put in, the first ones included. The chain
/// has no key and its digest is plain SHA-256, so it says nothing about who wrote it: whoever can rewrite the store can
/// compute it again, and whoever cuts off its newest events leaves a chain that holds. Both show only against a
/// <see cref="Head"/> kept where they cannot write, and only as far as that head reaches: events that were recorded after
/// it was taken can be removed unseen. The library signs nothing: to keep a head for others to rely on, the host puts it
/// in another system or signs it.
/// </para>
/// <para>
/// Specification: RFC 4251 section 5 (the data types); the chain is GoldBull design.
/// </para>
/// </remarks>
public sealed class SshAuditChain
{
	private readonly Lock _gate = new();
	private long _sequence;
	private byte[] _digest = [];

	/// <summary>Initializes a new instance of the <see cref="SshAuditChain"/> class.</summary>
	/// <param name="resumeFrom">The head of the chain to go on from; <see langword="null"/> starts a new one.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="resumeFrom"/> has a sequence number below 1 or a digest that is not 32 bytes long.
	/// </exception>
	public SshAuditChain(SshAuditChainHead? resumeFrom = null)
	{
		if (resumeFrom is null)
		{
			return;
		}

		ThrowIfNotAHead(resumeFrom, nameof(resumeFrom));
		_sequence = resumeFrom.Sequence;
		_digest = resumeFrom.Digest.ToArray();
	}

	/// <summary>Gets the newest point of the chain.</summary>
	/// <value><see langword="null"/> before the first event of a new chain.</value>
	public SshAuditChainHead? Head
	{
		get
		{
			lock (_gate)
			{
				return _sequence == 0 ? null : new SshAuditChainHead { Sequence = _sequence, Digest = _digest.ToArray() };
			}
		}
	}

	// The number the next event gets.
	internal long NextSequence
	{
		get
		{
			lock (_gate)
			{
				return _sequence + 1;
			}
		}
	}

	/// <summary>Gives an event the next sequence number and links it.</summary>
	/// <param name="auditEvent">The event. A sequence number it has is replaced.</param>
	/// <returns>A copy of the event and of its properties, with its sequence number, and its link.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="auditEvent"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when a property or a text the event needs has no value. The event then takes no sequence number.
	/// </exception>
	public SshAuditRecord Append(SshAuditEvent auditEvent)
	{
		ArgumentNullException.ThrowIfNull(auditEvent);

		return AppendSnapshot(SshAuditEncoding.Snapshot(auditEvent));
	}

	internal static bool IsHead(SshAuditChainHead head) => head.Sequence >= 1 && head.Digest.Length == SHA256.HashSizeInBytes;

	internal static void ThrowIfNotAHead(SshAuditChainHead head, string parameterName)
	{
		if (!IsHead(head))
		{
			throw new ArgumentException("A head has a sequence number of at least 1 and a SHA-256 digest.", parameterName);
		}
	}

	// For an event that is a snapshot already.
	internal SshAuditRecord AppendSnapshot(SshAuditEvent auditEvent)
	{
		lock (_gate)
		{
			SshAuditEvent numbered = auditEvent with { Sequence = _sequence + 1 };
			byte[] digest = SshAuditEncoding.Digest(numbered, _digest);

			// Copies, so that a sink that writes into what it is handed does not change the chain.
			SshAuditChainLink link = new() { PreviousDigest = _digest.ToArray(), Digest = digest.ToArray() };
			_sequence = numbered.Sequence;
			_digest = digest;

			return new SshAuditRecord(numbered, link);
		}
	}
}
