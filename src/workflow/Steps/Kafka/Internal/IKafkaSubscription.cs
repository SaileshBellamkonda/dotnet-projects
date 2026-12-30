// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Confluent.Kafka;

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>A consumer of one topic as a member of a group, which the tests replace.</summary>
/// <remarks>One thread uses it at a time.</remarks>
internal interface IKafkaSubscription : IDisposable
{
	/// <summary>Takes the next record, and keeps the membership of the group alive.</summary>
	/// <param name="timeout">How long to wait for one.</param>
	/// <returns>The record, or <see langword="null"/> when none came in time.</returns>
	/// <remarks>It has to be called more often than the maximum poll interval, also while no record can be taken.</remarks>
	KafkaRecord? Consume(TimeSpan timeout);

	/// <summary>Pauses and resumes the partitions that are assigned now.</summary>
	/// <param name="all">Whether to pause every one of them.</param>
	/// <param name="stopped">The partitions that are paused also when the others are not.</param>
	void SetPaused(bool all, IReadOnlySet<int> stopped);

	/// <summary>Takes the partitions that the group took away from this member, in calls of <see cref="Consume"/>, since the last call.</summary>
	/// <returns>The partitions.</returns>
	IReadOnlyCollection<int> TakeRevoked();

	/// <summary>Makes a partition give out a record again, and those after it.</summary>
	/// <param name="record">The first record to give out again.</param>
	void Rewind(KafkaRecord record);

	/// <summary>Commits for each partition the offset of the next record to read, and waits for the answer.</summary>
	/// <param name="offsets">The partitions and offsets.</param>
	void Commit(IReadOnlyCollection<(int Partition, long Offset)> offsets);

	/// <summary>Takes the latest error that the client reported on its own, such as a refused sign-in.</summary>
	/// <returns>The error, or <see langword="null"/> when there is none since the last call.</returns>
	KafkaException? TakeError();

	/// <summary>
	/// Gets what tells the records of the topic apart from those of a topic of the same name that replaced it: the id of the topic, or the id of the
	/// cluster where the broker gives topics none.
	/// </summary>
	/// <returns>The id.</returns>
	string ReadIdScope();
}
