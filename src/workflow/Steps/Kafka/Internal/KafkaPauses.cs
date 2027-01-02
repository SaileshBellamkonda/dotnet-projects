// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>Which partitions are paused, so that the client is told only what changes. One thread uses it.</summary>
/// <remarks>
/// A pause or resume makes the client drop what it fetched ahead for the partition, so neither is repeated on every poll. The client resumes a
/// partition that it is assigned again, which <see cref="Clear"/> follows.
/// </remarks>
internal sealed class KafkaPauses
{
	private readonly HashSet<int> _paused = [];

	/// <summary>Says what to pause and resume to reach the wanted state, and remembers it.</summary>
	/// <param name="assigned">The partitions that are assigned now.</param>
	/// <param name="all">Whether every one of them is to be paused.</param>
	/// <param name="stopped">The partitions that are paused also when the others are not.</param>
	/// <returns>The partitions to pause and those to resume.</returns>
	public (IReadOnlyList<int> Pause, IReadOnlyList<int> Resume) Change(IEnumerable<int> assigned, bool all, IReadOnlySet<int> stopped)
	{
		List<int> pause = [];
		List<int> resume = [];
		foreach (int partition in assigned)
		{
			if (all || stopped.Contains(partition))
			{
				if (_paused.Add(partition))
				{
					pause.Add(partition);
				}
			}
			else if (_paused.Remove(partition))
			{
				resume.Add(partition);
			}
		}

		return (pause, resume);
	}

	/// <summary>Forgets everything, when the assignment changes.</summary>
	public void Clear() => _paused.Clear();
}
