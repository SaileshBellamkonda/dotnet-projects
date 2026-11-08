// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke;

/// <summary>
/// Runs the steps of the smoke host one after the other and turns whatever a step throws into a failure line, so one broken area does not hide the result of the others.
/// </summary>
internal static class SmokeRunner
{
	/// <summary>Runs the steps.</summary>
	/// <param name="steps">The steps, in the order they run.</param>
	/// <param name="host">The application the steps use.</param>
	/// <param name="deadline">The token that ends the whole run.</param>
	/// <returns><see langword="true"/> when the run finished; <see langword="false"/> when the deadline ended it.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A step is isolated from the others: whatever it throws is reported as a failure of that step, with the type name on standard output and the details on standard error.")]
	internal static async Task<bool> RunAsync(IEnumerable<SmokeStep> steps, SmokeHost host, CancellationToken deadline)
	{
		ArgumentNullException.ThrowIfNull(steps);
		ArgumentNullException.ThrowIfNull(host);

		foreach (SmokeStep step in steps)
		{
			long started = Stopwatch.GetTimestamp();
			try
			{
				await step.Run(host, deadline);
				await Console.Error.WriteLineAsync($"step {step.Name}: {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0} ms");
			}
			catch (OperationCanceledException) when (deadline.IsCancellationRequested)
			{
				SmokeOutput.Fail("the run did not finish in time, in step " + step.Name);
				return false;
			}
			catch (Exception ex)
			{
				SmokeOutput.Fail("step " + step.Name + " threw " + ex.GetType().Name);
				await Console.Error.WriteLineAsync(ex.ToString());
			}
		}

		return true;
	}
}
