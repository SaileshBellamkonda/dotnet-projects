// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Behavior;

/// <summary>
/// Tests that a disabled log level costs nothing: the point of generated log methods.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HotPathAllocationTests
{
	/// <summary>
	/// Calling a method whose level is disabled allocates no memory.
	/// </summary>
	[Fact]
	[Trait("Category", "Perf")]
	public void OrderPlaced_WhenTheLevelIsDisabled_AllocatesNothing()
	{
		// Arrange
		CapturingLogger logger = new(LogLevel.Error);
		DateTime date = new(2026, 10, 29, 0, 0, 0, DateTimeKind.Unspecified);

		BehaviorLog.OrderPlaced(logger, 1, 1m, date);
		BehaviorLog.DiskFull(logger, "C:", 0.5, 1);

		// Act
		long before = GC.GetAllocatedBytesForCurrentThread();

		for (int i = 0; i < 1_000; i++)
		{
			BehaviorLog.OrderPlaced(logger, i, 1234.5m, date);
			BehaviorLog.DiskFull(logger, "C:", 0.5, i);
		}

		long after = GC.GetAllocatedBytesForCurrentThread();

		// Assert
		Assert.Equal(0, after - before);
	}

	/// <summary>
	/// An enabled call reaches the logger exactly once.
	/// </summary>
	[Fact]
	[Trait("Category", "Perf")]
	public void OrderPlaced_WhenTheLevelIsEnabled_LogsOnce()
	{
		// Arrange
		CapturingLogger logger = new();

		// Act
		BehaviorLog.OrderPlaced(logger, 1, 1m, DateTime.UnixEpoch);

		// Assert
		Assert.Single(logger.Entries);
	}
}
