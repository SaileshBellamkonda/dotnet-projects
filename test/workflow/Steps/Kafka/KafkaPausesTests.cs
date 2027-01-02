// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Kafka.Internal;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>The client drops what it fetched ahead on a pause or resume, so it is told only what changes.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KafkaPausesTests
{
	private static readonly HashSet<int> _none = [];

	[Fact]
	public void Change_PartitionsThatWereNeverPaused_AreNotResumed()
	{
		KafkaPauses pauses = new();

		(IReadOnlyList<int> pause, IReadOnlyList<int> resume) = pauses.Change([0, 1], all: false, _none);

		Assert.Empty(pause);
		Assert.Empty(resume);
	}

	[Fact]
	public void Change_SameWishAgain_AsksForNothing()
	{
		KafkaPauses pauses = new();
		Assert.Equal([0, 1], pauses.Change([0, 1], all: true, _none).Pause);
		(IReadOnlyList<int> pause, IReadOnlyList<int> resume) = pauses.Change([0, 1], all: true, _none);
		Assert.Empty(pause);
		Assert.Empty(resume);

		Assert.Equal([1], pauses.Change([0, 1], all: false, new HashSet<int> { 0 }).Resume);
		Assert.Equal([0], pauses.Change([0, 1], all: false, _none).Resume);
		Assert.Empty(pauses.Change([0, 1], all: false, _none).Resume);
	}

	// The client resumes what it is assigned again, so a partition that is still to be paused is paused again
	[Fact]
	public void Change_AfterTheAssignmentChanged_PausesAgain()
	{
		KafkaPauses pauses = new();
		_ = pauses.Change([0], all: true, _none);

		pauses.Clear();

		Assert.Equal([0], pauses.Change([0], all: true, _none).Pause);
	}
}
