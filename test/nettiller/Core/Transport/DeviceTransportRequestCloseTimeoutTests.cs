// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the validation of <see cref="DeviceTransportRequest.SessionCloseTimeout"/>: it must be positive, and it must be at most int.MaxValue milliseconds, the bound of the options validator and of the closer, so that no
/// transport hands a value to a wait that the wait cannot take.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceTransportRequestCloseTimeoutTests
{
	private const string NOT_POSITIVE = "SessionCloseTimeout: must be positive.";

	private const string TOO_LARGE = "SessionCloseTimeout: must be at most 2147483647 milliseconds.";

	private static DeviceTransportRequest Request(TimeSpan closeTimeout) =>
		new()
		{
			Host = "device.example",
			Port = 22,
			DeviceType = "linux",
			SessionCloseTimeout = closeTimeout,
		};

	/// <summary>Gets the close timeouts that are above the bound: one tick above it, a little more than 49.7 days, and the largest time span.</summary>
	/// <value>The time spans.</value>
	public static TheoryData<TimeSpan> AboveTheBound => new()
	{
		TimeSpan.FromMilliseconds(int.MaxValue) + TimeSpan.FromTicks(1),
		TimeSpan.FromDays(60),
		TimeSpan.MaxValue,
	};

	/// <summary>Gets the close timeouts that are not positive: zero, a negative duration and the infinite time span.</summary>
	/// <value>The time spans.</value>
	public static TheoryData<TimeSpan> NotPositive => new()
	{
		TimeSpan.Zero,
		TimeSpan.FromSeconds(-1),
		Timeout.InfiniteTimeSpan,
	};

	/// <summary>
	/// Verifies that the default, one millisecond and the largest value the closer and the options validator accept are all valid.
	/// </summary>
	[Fact]
	public void Validate_WithTheDefaultAndTheEdgeValues_FindsNoProblem()
	{
		// Assert
		Assert.Empty(new DeviceTransportRequest { Host = "device.example", Port = 22, DeviceType = "linux" }.Validate());
		Assert.Empty(Request(TimeSpan.FromMilliseconds(1)).Validate());
		Assert.Empty(Request(TimeSpan.FromMilliseconds(int.MaxValue)).Validate());
	}

	/// <summary>
	/// Verifies that a close timeout above the bound is one problem with a fixed message that names the member and quotes no value.
	/// </summary>
	/// <param name="closeTimeout">The close timeout.</param>
	[Theory]
	[MemberData(nameof(AboveTheBound))]
	public void Validate_WithACloseTimeoutAboveTheBound_ReportsOneFixedProblemForIt(TimeSpan closeTimeout)
	{
		// Act
		IReadOnlyList<string> problems = Request(closeTimeout).Validate();

		// Assert
		Assert.Equal(TOO_LARGE, Assert.Single(problems));
	}

	/// <summary>
	/// Verifies that a close timeout that is not positive keeps its own message, so the two bounds are told apart.
	/// </summary>
	/// <param name="closeTimeout">The close timeout.</param>
	[Theory]
	[MemberData(nameof(NotPositive))]
	public void Validate_WithACloseTimeoutThatIsNotPositive_ReportsOneFixedProblemForIt(TimeSpan closeTimeout)
	{
		// Act
		IReadOnlyList<string> problems = Request(closeTimeout).Validate();

		// Assert
		Assert.Equal(NOT_POSITIVE, Assert.Single(problems));
	}
}
