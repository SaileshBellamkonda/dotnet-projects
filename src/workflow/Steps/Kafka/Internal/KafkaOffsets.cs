// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>What was read from each partition and is not committed yet, in the order in which it was read. One thread uses it.</summary>
internal sealed class KafkaOffsets
{
	private readonly Dictionary<int, Queue<Entry>> _partitions = [];
	private readonly Dictionary<int, long> _latest = [];

	/// <summary>Records that a record was read.</summary>
	/// <param name="partition">The partition.</param>
	/// <param name="offset">The offset.</param>
	/// <returns>The entry, which the caller marks as settled.</returns>
	/// <remarks>
	/// An offset that does not come after the last one of the partition means that the partition is read again, so what was read before is
	/// forgotten: marking its entries then has no effect.
	/// </remarks>
	public Entry Add(int partition, long offset)
	{
		if (!_partitions.TryGetValue(partition, out Queue<Entry>? read) || offset <= _latest[partition])
		{
			read = new Queue<Entry>();
			_partitions[partition] = read;
		}

		Entry entry = new(offset);
		read.Enqueue(entry);
		_latest[partition] = offset;
		return entry;
	}

	/// <summary>Says whether an entry is still one of those that a commit waits for.</summary>
	/// <param name="partition">The partition of the entry.</param>
	/// <param name="entry">The entry.</param>
	/// <returns><see langword="false"/> when the partition was forgotten or is read again.</returns>
	public bool Tracks(int partition, Entry entry) => _partitions.TryGetValue(partition, out Queue<Entry>? read) && read.Contains(entry);

	/// <summary>Forgets a partition that was taken away, so that nothing of it is committed.</summary>
	/// <param name="partition">The partition.</param>
	public void Forget(int partition)
	{
		_ = _partitions.Remove(partition);
		_ = _latest.Remove(partition);
	}

	/// <summary>Takes what can be committed: per partition everything up to the first record that is not settled.</summary>
	/// <returns>The partitions that moved on, each with the offset of the next record to read.</returns>
	public IReadOnlyCollection<(int Partition, long Offset)> TakeCommittable()
	{
		List<(int Partition, long Offset)> moved = [];
		foreach ((int partition, Queue<Entry> read) in _partitions)
		{
			Entry? last = null;
			while (read.TryPeek(out Entry? next) && next.Settled)
			{
				last = read.Dequeue();
			}

			if (last is not null)
			{
				moved.Add((partition, last.Offset + 1));
			}
		}

		return moved;
	}

	/// <summary>A record that was read.</summary>
	/// <param name="offset">Its offset.</param>
	internal sealed class Entry(long offset)
	{
		/// <summary>Gets the offset.</summary>
		public long Offset { get; } = offset;

		/// <summary>Gets or sets whether the record is settled.</summary>
		public bool Settled { get; set; }
	}
}
