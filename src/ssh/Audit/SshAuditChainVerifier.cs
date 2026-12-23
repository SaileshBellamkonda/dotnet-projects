// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// Checks a stored or received chain.
/// </summary>
/// <remarks>
/// <para>
/// A chain starts at sequence number 1 with an empty previous digest, and each event after it has the next number and
/// the digest of the one before. The events are given from the first on: a later part of a chain alone is reported as
/// broken at its first event. The chain is not keyed: whoever can rewrite the store can rebuild it, so a head kept
/// elsewhere is what shows that. See <see cref="SshAuditChain"/> for the digest and for what a check cannot show.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshAuditChainVerifier
{
	/// <summary>Checks events, their digests and their links.</summary>
	/// <param name="records">The events in the order they were stored.</param>
	/// <param name="head">A head kept apart from them, or <see langword="null"/> when none is at hand.</param>
	/// <returns>The first fault, or that there is none.</returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="records"/> or one of them is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="head"/> has a sequence number below 1 or a digest that is not 32 bytes long.
	/// </exception>
	public static SshAuditVerification Verify(IReadOnlyList<SshAuditRecord> records, SshAuditChainHead? head = null)
	{
		ArgumentNullException.ThrowIfNull(records);
		SshAuditChainPoint[] points = new SshAuditChainPoint[records.Count];

		for (int index = 0; index < points.Length; index++)
		{
			SshAuditRecord record = records[index];
			ArgumentNullException.ThrowIfNull(record, nameof(records));
			points[index] = new SshAuditChainPoint(record.Event.Sequence, record.Chain.PreviousDigest, record.Chain.Digest);
		}

		return Walk(points, index => IsAltered(records[index]), head);
	}

	/// <summary>Checks the links alone, for events whose content is not at hand or was shortened on the way.</summary>
	/// <param name="points">The places in the order they were received.</param>
	/// <param name="head">A head kept apart from them, or <see langword="null"/> when none is at hand.</param>
	/// <returns>The first fault, or that there is none. It cannot be <see cref="SshAuditChainFault.Altered"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="points"/> or one of them is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="head"/> has a sequence number below 1 or a digest that is not 32 bytes long.
	/// </exception>
	public static SshAuditVerification VerifyLinks(IReadOnlyList<SshAuditChainPoint> points, SshAuditChainHead? head = null)
	{
		ArgumentNullException.ThrowIfNull(points);

		return Walk(points, static _ => false, head);
	}

	private static SshAuditVerification Walk(IReadOnlyList<SshAuditChainPoint> points, Func<int, bool> altered, SshAuditChainHead? head)
	{
		if (head is not null)
		{
			SshAuditChain.ThrowIfNotAHead(head, nameof(head));
		}

		long last = 0;
		ReadOnlyMemory<byte> previous = default;

		for (int index = 0; index < points.Count; index++)
		{
			SshAuditChainPoint point = points[index];
			ArgumentNullException.ThrowIfNull(point, nameof(points));

			SshAuditChainFault fault = point.Sequence != last + 1 || !point.PreviousDigest.Span.SequenceEqual(previous.Span)
				? SshAuditChainFault.NotLinked
				: altered(index) ? SshAuditChainFault.Altered : SshAuditChainFault.None;

			if (fault != SshAuditChainFault.None)
			{
				return new SshAuditVerification { Fault = fault, Position = index + 1, Sequence = point.Sequence, LastIntactSequence = last };
			}

			last = point.Sequence;
			previous = point.Digest;
		}

		if (head is null)
		{
			return new SshAuditVerification { Fault = SshAuditChainFault.None, LastIntactSequence = last };
		}

		if (head.Sequence > last)
		{
			return new SshAuditVerification { Fault = SshAuditChainFault.TailMissing, LastIntactSequence = last };
		}

		int at = (int)(head.Sequence - 1);

		// A chain that does not lead to the head was computed again, and then none of its events up to there is vouched for.
		return points[at].Digest.Span.SequenceEqual(head.Digest.Span)
			? new SshAuditVerification { Fault = SshAuditChainFault.None, LastIntactSequence = last }
			: new SshAuditVerification { Fault = SshAuditChainFault.NotLinked, Position = at + 1, Sequence = head.Sequence, LastIntactSequence = 0 };
	}

	private static bool IsAltered(SshAuditRecord record)
	{
		try
		{
			return !SshAuditEncoding.Digest(record.Event, record.Chain.PreviousDigest.Span).AsSpan().SequenceEqual(record.Chain.Digest.Span);
		}
		catch (ArgumentNullException)
		{
			// A chain holds no event without a text it needs, so this one is not what was stored.
			return true;
		}
	}
}
