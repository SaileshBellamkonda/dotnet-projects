// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the arguments that the methods of a fault description refuse. What the faults do is tested with the transport and with the hosts that use them; what a description keeps when it is derived from another is tested there too.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FaultPlanTests
{
	private static FaultPlan Add(int fault, string line) => fault switch
	{
		0 => FaultPlan.Empty.DropBefore(line),
		1 => FaultPlan.Empty.DropAfter(line),
		2 => FaultPlan.Empty.Delay(line, TimeSpan.FromSeconds(1)),
		3 => FaultPlan.Empty.FloodGarbage(line, 10),
		4 => FaultPlan.Empty.FloodAnsi(line, 10),
		5 => FaultPlan.Empty.SplitPrompt(line, 1, TimeSpan.FromSeconds(1)),
		_ => throw new ArgumentOutOfRangeException(nameof(fault), "The test names a fault that the description does not have."),
	};

	/// <summary>
	/// Verifies that every fault that belongs to a line refuses a missing line and names the parameter.
	/// </summary>
	/// <param name="fault">The fault: drop before, drop after, delay, garbage flood, escape flood, split prompt.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	public void Add_WithANullLine_Throws(int fault)
	{
		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => Add(fault, null!));

		// Assert
		Assert.Equal("line", failure.ParamName);
	}

	/// <summary>
	/// Verifies that every fault that belongs to a line refuses an empty line and a line of white space and names the parameter.
	/// </summary>
	/// <param name="fault">The fault: drop before, drop after, delay, garbage flood, escape flood, split prompt.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData(0, "")]
	[InlineData(1, " ")]
	[InlineData(2, "\t")]
	[InlineData(3, "")]
	[InlineData(4, " ")]
	[InlineData(5, "\t")]
	public void Add_WithABlankLine_Throws(int fault, string line)
	{
		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => Add(fault, line));

		// Assert
		Assert.Equal("line", failure.ParamName);
	}

	/// <summary>
	/// Verifies that a delay and a gap must be longer than zero: zero and a negative time are refused with the fixed message and name the parameter, and the shortest time that is longer than zero is taken.
	/// </summary>
	[Fact]
	public void Delay_AndSplitPrompt_RefuseATimeThatIsNotLongerThanZero()
	{
		// Act
		ArgumentOutOfRangeException[] failures =
		[
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.Delay("commit", TimeSpan.Zero)),
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.Delay("commit", TimeSpan.FromTicks(-1))),
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.SplitPrompt("commit", 1, TimeSpan.Zero)),
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.SplitPrompt("commit", 1, TimeSpan.FromTicks(-1))),
		];
		FaultPlan delayed = FaultPlan.Empty.Delay("commit", TimeSpan.FromTicks(1));
		FaultPlan split = FaultPlan.Empty.SplitPrompt("commit", 1, TimeSpan.FromTicks(1));

		// Assert
		string?[] names = [.. failures.Select(static failure => failure.ParamName)];
		Assert.Equal(["delay", "delay", "gap", "gap"], names);
		Assert.All(failures.Take(2), static failure => Assert.StartsWith("The delay must be longer than zero and not longer than 365 days.", failure.Message, StringComparison.Ordinal));
		Assert.All(failures.Skip(2), static failure => Assert.StartsWith("The gap must be longer than zero and not longer than 365 days.", failure.Message, StringComparison.Ordinal));
		Assert.NotSame(FaultPlan.Empty, delayed);
		Assert.NotSame(FaultPlan.Empty, split);
	}

	/// <summary>
	/// Verifies the longest delay and gap: 365 days are taken, so that the moment of release cannot overflow the clock, and one tick more is refused, with the fixed message, the value and the name of the parameter. A longer time is refused and not cut short, however long it is.
	/// </summary>
	[Fact]
	public void Delay_AndSplitPrompt_TakeTheLongestTime_AndRefuseOneTickMore()
	{
		// Arrange
		TimeSpan longest = TimeSpan.FromDays(365);

		// Act
		FaultPlan delayed = FaultPlan.Empty.Delay("commit", longest);
		FaultPlan split = FaultPlan.Empty.SplitPrompt("commit", 1, longest);
		ArgumentOutOfRangeException[] failures =
		[
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.Delay("commit", longest + TimeSpan.FromTicks(1))),
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.Delay("commit", TimeSpan.MaxValue)),
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.SplitPrompt("commit", 1, longest + TimeSpan.FromTicks(1))),
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.SplitPrompt("commit", 1, TimeSpan.MaxValue)),
		];

		// Assert
		Assert.NotSame(FaultPlan.Empty, delayed);
		Assert.NotSame(FaultPlan.Empty, split);
		string?[] names = [.. failures.Select(static failure => failure.ParamName)];
		TimeSpan[] values = [.. failures.Select(static failure => (TimeSpan)failure.ActualValue!)];
		Assert.Equal(["delay", "delay", "gap", "gap"], names);
		Assert.Equal([longest + TimeSpan.FromTicks(1), TimeSpan.MaxValue, longest + TimeSpan.FromTicks(1), TimeSpan.MaxValue], values);
		Assert.All(failures, static failure => Assert.Contains("not longer than 365 days.", failure.Message, StringComparison.Ordinal));
	}

	// A fault with a number or a time that is out of range, whatever the line: 0 a delay of zero, 1 a garbage flood of nothing, 2 an escape flood of nothing, 3 a split with no tail, 4 a split with no gap, 5 a split with neither.
	private static FaultPlan AddWithBadNumber(int fault, string line) => fault switch
	{
		0 => FaultPlan.Empty.Delay(line, TimeSpan.Zero),
		1 => FaultPlan.Empty.FloodGarbage(line, 0),
		2 => FaultPlan.Empty.FloodAnsi(line, 0),
		3 => FaultPlan.Empty.SplitPrompt(line, 0, TimeSpan.FromSeconds(1)),
		4 => FaultPlan.Empty.SplitPrompt(line, 1, TimeSpan.Zero),
		5 => FaultPlan.Empty.SplitPrompt(line, 0, TimeSpan.Zero),
		_ => throw new ArgumentOutOfRangeException(nameof(fault), "The test names a fault that the description does not have."),
	};

	/// <summary>
	/// Verifies that the line is checked before the number or the time: a call with a missing line and a number that is out of range reports the missing line, and a call with a blank line and such a number reports the blank line.
	/// </summary>
	/// <param name="fault">The fault with a bad number: delay, garbage flood, escape flood, split with no tail, split with no gap, split with neither.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	public void Add_WithABadLineAndABadNumber_ReportsTheLine(int fault)
	{
		// Act
		ArgumentNullException missing = Assert.Throws<ArgumentNullException>(() => AddWithBadNumber(fault, null!));
		ArgumentException blank = Assert.Throws<ArgumentException>(() => AddWithBadNumber(fault, " "));

		// Assert
		Assert.Equal(("line", "line"), (missing.ParamName, blank.ParamName));
	}

	/// <summary>
	/// Verifies that the size of a flood and the part of a split prompt that is held back must be at least one: zero and a negative number are refused and name the parameter, and one is taken.
	/// </summary>
	[Fact]
	public void FloodsAndSplitPrompt_RefuseASizeThatIsNotAtLeastOne()
	{
		// Act
		string?[] names =
		[
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.FloodGarbage("show version", 0)).ParamName,
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.FloodGarbage("show version", -1)).ParamName,
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.FloodAnsi("show version", 0)).ParamName,
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.FloodAnsi("show version", -1)).ParamName,
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.SplitPrompt("show version", 0, TimeSpan.FromSeconds(1))).ParamName,
			Assert.Throws<ArgumentOutOfRangeException>(() => FaultPlan.Empty.SplitPrompt("show version", -1, TimeSpan.FromSeconds(1))).ParamName,
		];
		FaultPlan oneGarbage = FaultPlan.Empty.FloodGarbage("show version", 1);
		FaultPlan oneAnsi = FaultPlan.Empty.FloodAnsi("show version", 1);
		FaultPlan oneTail = FaultPlan.Empty.SplitPrompt("show version", 1, TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal(["characters", "characters", "characters", "characters", "tail", "tail"], names);
		Assert.NotSame(FaultPlan.Empty, oneGarbage);
		Assert.NotSame(FaultPlan.Empty, oneAnsi);
		Assert.NotSame(FaultPlan.Empty, oneTail);
	}

	/// <summary>
	/// Verifies that the output of an expired password refuses a missing output, an empty one and one of white space, and names the parameter.
	/// </summary>
	[Fact]
	public void ExpirePassword_WithoutOutput_Throws()
	{
		// Act
		ArgumentNullException missing = Assert.Throws<ArgumentNullException>(() => FaultPlan.Empty.ExpirePassword(null!));
		ArgumentException empty = Assert.Throws<ArgumentException>(() => FaultPlan.Empty.ExpirePassword(string.Empty));
		ArgumentException blank = Assert.Throws<ArgumentException>(() => FaultPlan.Empty.ExpirePassword("  "));

		// Assert
		Assert.Equal(("output", "output", "output"), (missing.ParamName, empty.ParamName, blank.ParamName));
	}

	/// <summary>
	/// Verifies that the description of a healthy device is one shared value and that a method on it gives another value, so the shared one stays what it is.
	/// </summary>
	[Fact]
	public void Empty_IsOneSharedValue_AndAFaultNeverChangesIt()
	{
		// Act
		FaultPlan first = FaultPlan.Empty;
		FaultPlan derived = first.DropAfter("commit");

		// Assert
		Assert.Same(first, FaultPlan.Empty);
		Assert.NotSame(first, derived);
	}
}
