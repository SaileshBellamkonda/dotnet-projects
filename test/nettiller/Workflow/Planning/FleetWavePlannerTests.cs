// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="FleetWavePlanner"/>: canary split, chunking, resumption index, pauses, and argument checks.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FleetWavePlannerTests
{
	private static string Describe(FleetWave wave) => wave.IsCanary ? $"c{wave.Start}" : $"w{wave.Start}+{wave.Count}";

	private static string Describe(IEnumerable<FleetWave> waves) => string.Join(",", waves.Select(Describe));

	#region Plan

	/// <summary>
	/// Verifies the schedule for representative shapes: canary devices become single-device waves and the rest are chunked, the last chunk possibly smaller.
	/// </summary>
	[Theory]
	[InlineData(0, 0, 3, "")]
	[InlineData(1, 0, 3, "w0+1")]
	[InlineData(3, 0, 3, "w0+3")]
	[InlineData(7, 0, 3, "w0+3,w3+3,w6+1")]
	[InlineData(7, 2, 3, "c0,c1,w2+3,w5+2")]
	[InlineData(2, 5, 3, "c0,c1")]
	[InlineData(6, 0, 6, "w0+6")]
	[InlineData(5, 1, 10, "c0,w1+4")]
	[InlineData(3, 0, 1, "w0+1,w1+1,w2+1")]
	[InlineData(4, 4, 2, "c0,c1,c2,c3")]
	[InlineData(1, 1, 1, "c0")]
	public void Plan_ShapeTable_ProducesExpectedWaves(int total, int canaryCount, int waveSize, string expected)
	{
		// Act
		IReadOnlyList<FleetWave> waves = FleetWavePlanner.Plan(total, canaryCount, waveSize);

		// Assert
		Assert.Equal(expected, Describe(waves));
	}

	/// <summary>
	/// Verifies the schedule for the largest supported fleet: one canary and waves of ten cover 500 devices in 51 waves.
	/// </summary>
	[Fact]
	public void Plan_MaximumFleet_HasExpectedWaveCount()
	{
		// Act
		IReadOnlyList<FleetWave> waves = FleetWavePlanner.Plan(NetTillerWorkflowConstants.MAX_FLEET_TARGETS, 1, 10);

		// Assert
		Assert.Equal(51, waves.Count);
		Assert.True(waves[0].IsCanary);
		Assert.Equal(9, waves[^1].Count);
	}

	/// <summary>
	/// Verifies, for every combination in a grid, that the waves cover each index exactly once, in order, without gaps, and respect the size limits.
	/// </summary>
	[Fact]
	public void Plan_EveryShapeInAGrid_CoversEachIndexExactlyOnce()
	{
		for (int total = 0; total <= 30; total++)
		{
			for (int canaryCount = 0; canaryCount <= 6; canaryCount++)
			{
				for (int waveSize = 1; waveSize <= 8; waveSize++)
				{
					// Act
					IReadOnlyList<FleetWave> waves = FleetWavePlanner.Plan(total, canaryCount, waveSize);

					// Assert
					int expectedStart = 0;
					foreach (FleetWave wave in waves)
					{
						Assert.Equal(expectedStart, wave.Start);
						Assert.InRange(wave.Count, 1, wave.IsCanary ? 1 : waveSize);
						Assert.Equal(wave.Start < Math.Min(canaryCount, total), wave.IsCanary);
						expectedStart = wave.End;
					}

					Assert.Equal(total, expectedStart);
				}
			}
		}
	}

	#endregion

	#region NextWave

	/// <summary>
	/// Verifies that resuming at any index returns the wave a full plan would have started there, which is what continue-as-new relies on.
	/// </summary>
	[Fact]
	public void NextWave_ResumingAtAWaveBoundary_MatchesThePlan()
	{
		// Arrange
		IReadOnlyList<FleetWave> plan = FleetWavePlanner.Plan(17, 2, 4);

		// Act & Assert
		foreach (FleetWave expected in plan)
		{
			Assert.Equal(expected, FleetWavePlanner.NextWave(17, expected.Start, 2, 4));
		}
	}

	/// <summary>
	/// Verifies that no wave remains once every device has been processed.
	/// </summary>
	[Fact]
	public void NextWave_AtTheEnd_ReturnsNull()
	{
		// Act & Assert
		Assert.Null(FleetWavePlanner.NextWave(5, 5, 1, 2));
		Assert.Null(FleetWavePlanner.NextWave(0, 0, 0, 1));
	}

	/// <summary>
	/// Verifies that every out-of-range argument is rejected.
	/// </summary>
	[Theory]
	[InlineData(-1, 0, 0, 1)]
	[InlineData(3, -1, 0, 1)]
	[InlineData(3, 4, 0, 1)]
	[InlineData(3, 0, -1, 1)]
	[InlineData(3, 0, 0, 0)]
	[InlineData(3, 0, 0, -2)]
	public void NextWave_ArgumentOutOfRange_Throws(int total, int startIndex, int canaryCount, int waveSize)
	{
		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => FleetWavePlanner.NextWave(total, startIndex, canaryCount, waveSize));
	}

	#endregion

	#region ShouldPauseBefore

	/// <summary>
	/// Verifies the pause rule: canary waves and the very first wave never wait; every other regular wave does.
	/// </summary>
	[Theory]
	[InlineData(0, 1, true, false)]
	[InlineData(3, 1, true, false)]
	[InlineData(0, 4, false, false)]
	[InlineData(1, 4, false, true)]
	[InlineData(4, 4, false, true)]
	public void ShouldPauseBefore_Table_MatchesTheRule(int start, int count, bool isCanary, bool expected)
	{
		// Act & Assert
		Assert.Equal(expected, FleetWavePlanner.ShouldPauseBefore(new FleetWave(start, count, isCanary)));
	}

	#endregion
}
