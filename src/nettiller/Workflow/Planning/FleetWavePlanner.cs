// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Splits an ordered list of devices into canary and regular waves.
/// </summary>
/// <remarks>
/// <para>
/// The first <c>canaryCount</c> devices each form a canary wave of one device, so they run strictly one after the other.
/// The remaining devices are chunked into waves of <c>waveSize</c>; the last wave may be smaller. The planner is pure: it
/// knows nothing about devices, only their count, and returns the same schedule for the same numbers.
/// </para>
/// <para>
/// A fleet orchestration that continues as new resumes at the first device it has not processed, so the planner answers
/// "what is the wave that starts at this index" rather than materializing the whole schedule.
/// </para>
/// </remarks>
internal static class FleetWavePlanner
{
	/// <summary>
	/// Gets the wave that starts at a given index.
	/// </summary>
	/// <param name="total">The number of devices in the list.</param>
	/// <param name="startIndex">The index of the first device that has not been processed.</param>
	/// <param name="canaryCount">The number of leading devices processed one at a time. Values above <paramref name="total"/> are clamped.</param>
	/// <param name="waveSize">The number of devices in a regular wave.</param>
	/// <returns>The next wave, or <see langword="null"/> when every device has been processed.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="total"/> or <paramref name="canaryCount"/> is negative, <paramref name="startIndex"/> is outside
	/// <c>0..total</c>, or <paramref name="waveSize"/> is less than 1.
	/// </exception>
	public static FleetWave? NextWave(int total, int startIndex, int canaryCount, int waveSize)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(total);
		ArgumentOutOfRangeException.ThrowIfNegative(canaryCount);
		ArgumentOutOfRangeException.ThrowIfLessThan(waveSize, 1);
		ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(startIndex, total);

		if (startIndex >= total)
		{
			return null;
		}

		int canaries = Math.Min(canaryCount, total);
		if (startIndex < canaries)
		{
			return new FleetWave(startIndex, 1, IsCanary: true);
		}

		return new FleetWave(startIndex, Math.Min(waveSize, total - startIndex), IsCanary: false);
	}

	/// <summary>
	/// Materializes the whole schedule.
	/// </summary>
	/// <param name="total">The number of devices in the list.</param>
	/// <param name="canaryCount">The number of leading devices processed one at a time.</param>
	/// <param name="waveSize">The number of devices in a regular wave.</param>
	/// <returns>The waves in execution order, covering every index exactly once.</returns>
	/// <exception cref="ArgumentOutOfRangeException">An argument is out of range (see <see cref="NextWave"/>).</exception>
	public static IReadOnlyList<FleetWave> Plan(int total, int canaryCount, int waveSize)
	{
		List<FleetWave> waves = [];
		int index = 0;
		while (NextWave(total, index, canaryCount, waveSize) is { } wave)
		{
			waves.Add(wave);
			index = wave.End;
		}

		return waves;
	}

	/// <summary>
	/// Decides whether the orchestration waits before starting a wave.
	/// </summary>
	/// <param name="wave">The wave about to start.</param>
	/// <returns>
	/// <see langword="true"/> for a regular wave that is not the first wave of the run; canary waves and the first wave
	/// never wait.
	/// </returns>
	public static bool ShouldPauseBefore(FleetWave wave) => !wave.IsCanary && wave.Start > 0;
}
