// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>Keeps the duration of every call of each iteration and summarizes those of the last iterations.</summary>
/// <param name="measuredIterations">The number of iterations, counted from the last one, that the summary covers.</param>
internal sealed class StepLatencies(int measuredIterations)
{
	private readonly List<double[]> _iterations = [];

	/// <summary>Starts the next iteration.</summary>
	/// <param name="calls">The number of calls the iteration makes.</param>
	public void StartIteration(int calls) => _iterations.Add(new double[calls]);

	/// <summary>Records the duration of one call of the current iteration.</summary>
	/// <param name="call">The index of the call, unique within the iteration.</param>
	/// <param name="elapsed">How long the call took.</param>
	public void Record(int call, TimeSpan elapsed) => _iterations[^1][call] = elapsed.TotalMilliseconds;

	/// <summary>Summarizes the calls of the measured iterations.</summary>
	/// <returns>The number of calls and their p50 and p99 in milliseconds, by nearest rank.</returns>
	public string Summarize()
	{
		double[] sorted = [.. _iterations.TakeLast(measuredIterations).SelectMany(static iteration => iteration)];
		if (sorted.Length == 0)
		{
			return "no calls";
		}

		Array.Sort(sorted);
		return string.Create(CultureInfo.InvariantCulture, $"calls={sorted.Length} p50={Percentile(sorted, 50):F3} ms p99={Percentile(sorted, 99):F3} ms");
	}

	private static double Percentile(double[] sorted, int percentile) => sorted[(((sorted.Length * percentile) + 99) / 100) - 1];
}
