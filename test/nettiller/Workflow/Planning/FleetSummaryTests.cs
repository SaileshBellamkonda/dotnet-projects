// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="FleetSummary"/>: starting and resuming, merging waves, aborting, completing, and the bound.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FleetSummaryTests
{
	private static FleetDeviceEntryV2 Ok(string name) => new(name, "Succeeded", Failed: false);

	private static FleetDeviceEntryV2 Bad(string name, string code = DeviceErrorCodes.AUTH_FAILED) => new(name, "Failed", Failed: true) { ErrorCode = code };

	#region Start

	/// <summary>
	/// Verifies that the first execution starts with an empty summary of the right size.
	/// </summary>
	[Fact]
	public void Start_WithoutCarriedProgress_IsEmpty()
	{
		// Act
		FleetSummaryV2 summary = FleetSummary.Start(5, null);

		// Assert
		Assert.Equal(5, summary.Total);
		Assert.Empty(summary.Devices);
		Assert.False(summary.Aborted);
	}

	/// <summary>
	/// Verifies that carried progress for the same list is resumed as is.
	/// </summary>
	[Fact]
	public void Start_WithMatchingCarriedProgress_ReturnsIt()
	{
		// Arrange
		FleetSummaryV2 carried = new(3, [Ok("a"), Ok("b")]) { Succeeded = 2 };

		// Act & Assert
		Assert.Same(carried, FleetSummary.Start(3, carried));
	}

	/// <summary>
	/// Verifies that carried progress that does not fit the target list (a different total, or more entries than devices) is rejected.
	/// </summary>
	[Fact]
	public void Start_WithMismatchedCarriedProgress_Throws()
	{
		// Act & Assert
		Assert.Throws<InvalidOperationException>(() => FleetSummary.Start(4, new FleetSummaryV2(3, [])));
		Assert.Throws<InvalidOperationException>(() => FleetSummary.Start(1, new FleetSummaryV2(1, [Ok("a"), Ok("b")])));
	}

	#endregion

	#region Append

	/// <summary>
	/// Verifies that appending waves keeps input order and recomputes the counts, and that only regular waves advance the wave counter.
	/// </summary>
	[Fact]
	public void Append_MergesEntriesInOrderAndCounts()
	{
		// Arrange
		FleetSummaryV2 summary = FleetSummary.Start(5, null);

		// Act
		summary = FleetSummary.Append(summary, [Ok("a")], regularWave: false);
		summary = FleetSummary.Append(summary, [Bad("b"), Ok("c")], regularWave: true);
		summary = FleetSummary.Append(summary, [Bad("d")], regularWave: true);

		// Assert
		Assert.Equal(["a", "b", "c", "d"], summary.Devices.Select(static entry => entry.Name));
		Assert.Equal(2, summary.Succeeded);
		Assert.Equal(2, summary.Failed);
		Assert.Equal(2, summary.WavesCompleted);
		Assert.Equal(5, summary.Total);
	}

	/// <summary>
	/// Verifies that appending never mutates the summary it started from, which matters because the workflow may hold the same instance in a continue-as-new input.
	/// </summary>
	[Fact]
	public void Append_DoesNotMutateTheOriginal()
	{
		// Arrange
		FleetSummaryV2 original = FleetSummary.Start(3, null);

		// Act
		FleetSummaryV2 merged = FleetSummary.Append(original, [Ok("a")], regularWave: true);

		// Assert
		Assert.Empty(original.Devices);
		Assert.Single(merged.Devices);
		Assert.Equal(0, original.WavesCompleted);
	}

	/// <summary>
	/// Verifies that the entries are kept as supplied, including error codes and hashes.
	/// </summary>
	[Fact]
	public void Append_KeepsEntryDetails()
	{
		// Arrange
		FleetDeviceEntryV2 entry = new("r1", "Applied", Failed: false) { BeforeSha256 = "AA", AfterSha256 = "BB", Changed = true };

		// Act
		FleetSummaryV2 summary = FleetSummary.Append(FleetSummary.Start(1, null), [entry], regularWave: true);

		// Assert
		Assert.Equal(entry, summary.Devices[0]);
	}

	/// <summary>
	/// Verifies that null arguments are rejected.
	/// </summary>
	[Fact]
	public void Append_NullArguments_Throw()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => FleetSummary.Append(null!, [], regularWave: true));
		Assert.Throws<ArgumentNullException>(() => FleetSummary.Append(FleetSummary.Start(1, null), null!, regularWave: true));
	}

	#endregion

	#region Abort and Complete

	/// <summary>
	/// Verifies that aborting marks the summary, counts the devices that were not attempted, and keeps the entries.
	/// </summary>
	[Fact]
	public void Abort_MarksAbortedAndCountsNotAttempted()
	{
		// Arrange
		FleetSummaryV2 summary = FleetSummary.Append(FleetSummary.Start(10, null), [Bad("a"), Ok("b")], regularWave: true);

		// Act
		FleetSummaryV2 aborted = FleetSummary.Abort(summary, "Too many failures.");

		// Assert
		Assert.True(aborted.Aborted);
		Assert.Equal("Too many failures.", aborted.AbortReason);
		Assert.Equal(8, aborted.NotAttempted);
		Assert.Equal(2, aborted.Devices.Count);
	}

	/// <summary>
	/// Verifies that the abort reason is cut to its bound, and that a missing reason stays missing.
	/// </summary>
	[Fact]
	public void Abort_BoundsTheReason()
	{
		// Act
		FleetSummaryV2 longReason = FleetSummary.Abort(FleetSummary.Start(1, null), new string('x', 5000));
		FleetSummaryV2 noReason = FleetSummary.Abort(FleetSummary.Start(1, null), null);

		// Assert
		Assert.Equal(FleetSummary.MAX_REASON_LENGTH, longReason.AbortReason!.Length);
		Assert.Null(noReason.AbortReason);
		Assert.True(noReason.Aborted);
	}

	/// <summary>
	/// Verifies that completing a run that processed every device leaves nothing unattempted and does not mark it aborted.
	/// </summary>
	[Fact]
	public void Complete_WhenEverythingRan_HasNoNotAttempted()
	{
		// Arrange
		FleetSummaryV2 summary = FleetSummary.Append(FleetSummary.Start(2, null), [Ok("a"), Ok("b")], regularWave: true);

		// Act
		FleetSummaryV2 done = FleetSummary.Complete(summary);

		// Assert
		Assert.Equal(0, done.NotAttempted);
		Assert.False(done.Aborted);
	}

	#endregion

	#region Bound

	/// <summary>
	/// Verifies that carrying a full-size fleet through several continue-as-new hops never grows beyond one entry per device.
	/// </summary>
	[Fact]
	public void CarryOver_AcrossManyHops_StaysBoundedByTheTargetCount()
	{
		// Arrange
		int total = NetTillerWorkflowConstants.MAX_FLEET_TARGETS;
		FleetSummaryV2 summary = FleetSummary.Start(total, null);

		// Act
		for (int start = 0; start < total; start += 200)
		{
			FleetSummaryV2 carried = FleetSummary.Start(total, summary);
			summary = FleetSummary.Append(carried, [.. Enumerable.Range(start, Math.Min(200, total - start)).Select(static index => Ok("r" + index.ToString(CultureInfo.InvariantCulture)))], regularWave: true);
		}

		// Assert
		Assert.Equal(total, summary.Devices.Count);
		Assert.Equal(total, summary.Succeeded);
		Assert.Equal(total, summary.Devices.Select(static entry => entry.Name).Distinct(StringComparer.Ordinal).Count());
	}

	#endregion
}
