// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of <see cref="ContractCheck"/>, the assertions that the contract scenario sets of the package make: each throws a <see cref="ContractViolationException"/> whose message names what was observed, in the exact words
/// pinned here, because a failing scenario is read from that message alone.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ContractCheckTests
{
	// The bound of a call that must hang: short, because the test waits for it.
	private static readonly TimeSpan _hang = TimeSpan.FromMilliseconds(40);

	// The bound of a call that must finish: generous, so that a busy machine cannot turn a pass into a failure.
	private static readonly TimeSpan _generous = TimeSpan.FromSeconds(30);

	#region Plain assertions

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Fail"/> builds the exception without throwing it, with the text it was given.
	/// </summary>
	[Fact]
	public void Fail_WithAText_BuildsTheViolationWithThatText()
	{
		// Arrange / Act
		ContractViolationException violation = ContractCheck.Fail("the clause was broken");

		// Assert
		Assert.Equal("the clause was broken", violation.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.NotApplicable"/> builds the not-applicable ending without throwing it, with the reason it was given.
	/// </summary>
	[Fact]
	public void NotApplicable_WithAReason_BuildsTheEndingWithThatReason()
	{
		// Arrange / Act
		ContractNotApplicableException notApplicable = ContractCheck.NotApplicable("no peer to drive");

		// Assert
		Assert.Equal("no peer to drive", notApplicable.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Requires"/> ends the scenario as not applicable, with the reason, when the condition does not hold, and does nothing when it holds.
	/// </summary>
	[Fact]
	public void Requires_WhenTheConditionDoesNotHold_EndsTheScenarioAsNotApplicable()
	{
		// Arrange / Act
		ContractCheck.Requires(true, "never read");
		ContractNotApplicableException thrown = Assert.Throws<ContractNotApplicableException>(() => ContractCheck.Requires(false, "the device has no second channel"));

		// Assert
		Assert.Equal("the device has no second channel", thrown.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.True"/> throws the message it was given when the condition does not hold, and nothing otherwise.
	/// </summary>
	[Fact]
	public void True_WithAFalseCondition_ThrowsTheGivenMessage()
	{
		// Arrange / Act
		ContractCheck.True(true, "never read");
		ContractViolationException thrown = Assert.Throws<ContractViolationException>(() => ContractCheck.True(false, "expected the wait to end"));

		// Assert
		Assert.Equal("expected the wait to end", thrown.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.False"/> throws the message it was given when the condition holds, and nothing otherwise.
	/// </summary>
	[Fact]
	public void False_WithATrueCondition_ThrowsTheGivenMessage()
	{
		// Arrange / Act
		ContractCheck.False(false, "never read");
		ContractViolationException thrown = Assert.Throws<ContractViolationException>(() => ContractCheck.False(true, "expected the channel to stay open"));

		// Assert
		Assert.Equal("expected the channel to stay open", thrown.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Equal{T}"/> describes both numbers when they differ and passes when they are equal.
	/// </summary>
	[Theory]
	[InlineData(1, 2, "count: expected 1 but was 2.")]
	[InlineData(7, 7, null)]
	public void Equal_OfNumbers_ReportsBothValuesOrPasses(int expected, int actual, string? message)
	{
		// Arrange / Act
		ContractViolationException? thrown = Record.Exception(() => ContractCheck.Equal(expected, actual, "count")) as ContractViolationException;

		// Assert
		Assert.Equal(message, thrown?.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Equal{T}"/> of two texts and of a text and a missing value puts the texts between quotes and writes a missing value as null.
	/// </summary>
	[Fact]
	public void Equal_OfTextsAndNull_QuotesTheTextAndNamesTheMissingValue()
	{
		// Arrange / Act
		ContractViolationException texts = Assert.Throws<ContractViolationException>(() => ContractCheck.Equal("a", "b", "name"));
		ContractViolationException missing = Assert.Throws<ContractViolationException>(() => ContractCheck.Equal<string?>("a", null, "name"));

		// Assert
		Assert.Equal("name: expected \"a\" but was \"b\".", texts.Message);
		Assert.Equal("name: expected \"a\" but was null.", missing.Message);
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that <see cref="ContractCheck.EqualText"/> refuses a missing text with an <see cref="ArgumentNullException"/> that names the parameter.
	/// </summary>
	[Fact]
	public void EqualText_WithAMissingText_RefusesItNamingTheParameter()
	{
		// Arrange / Act
		ArgumentNullException expected = Assert.Throws<ArgumentNullException>(() => ContractCheck.EqualText(null!, "a", "t"));
		ArgumentNullException actual = Assert.Throws<ArgumentNullException>(() => ContractCheck.EqualText("a", null!, "t"));

		// Assert
		Assert.Equal("expected", expected.ParamName);
		Assert.Equal("actual", actual.ParamName);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Throws{TException}"/> refuses a missing call with an <see cref="ArgumentNullException"/> that names the parameter.
	/// </summary>
	[Fact]
	public void Throws_WithAMissingCall_RefusesItNamingTheParameter()
	{
		// Arrange / Act
		ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() => ContractCheck.Throws<ArgumentException>(null!, "t"));

		// Assert
		Assert.Equal("action", thrown.ParamName);
	}

	/// <summary>
	/// Verifies that both <see cref="ContractCheck.CompletesWithinAsync(Task, TimeSpan, string, CancellationToken)"/> overloads refuse a missing task with an <see cref="ArgumentNullException"/> that names the parameter.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsync_WithAMissingTask_RefusesItNamingTheParameter()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Act
		ArgumentNullException task = await Assert.ThrowsAsync<ArgumentNullException>(() => ContractCheck.CompletesWithinAsync((Task)null!, _hang, "t", cancellationToken));
		ArgumentNullException typedTask = await Assert.ThrowsAsync<ArgumentNullException>(() => ContractCheck.CompletesWithinAsync((Task<int>)null!, _hang, "t", cancellationToken));

		// Assert
		Assert.Equal("task", task.ParamName);
		Assert.Equal("task", typedTask.ParamName);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsAsync{TException}"/> refuses a missing call with an <see cref="ArgumentNullException"/> that names the parameter.
	/// </summary>
	[Fact]
	public async Task ThrowsAsync_WithAMissingCall_RefusesItNamingTheParameter()
	{
		// Arrange / Act
		ArgumentNullException thrown = await Assert.ThrowsAsync<ArgumentNullException>(() => ContractCheck.ThrowsAsync<ArgumentException>(null!, "t"));

		// Assert
		Assert.Equal("action", thrown.ParamName);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsAnyAsync"/> refuses a missing call with an <see cref="ArgumentNullException"/> that names the parameter.
	/// </summary>
	[Fact]
	public async Task ThrowsAnyAsync_WithAMissingCall_RefusesItNamingTheParameter()
	{
		// Arrange / Act
		ArgumentNullException thrown = await Assert.ThrowsAsync<ArgumentNullException>(() => ContractCheck.ThrowsAnyAsync(null!, "t"));

		// Assert
		Assert.Equal("action", thrown.ParamName);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.DoesNotThrowAsync"/> refuses a missing call with an <see cref="ArgumentNullException"/> that names the parameter.
	/// </summary>
	[Fact]
	public async Task DoesNotThrowAsync_WithAMissingCall_RefusesItNamingTheParameter()
	{
		// Arrange / Act
		ArgumentNullException thrown = await Assert.ThrowsAsync<ArgumentNullException>(() => ContractCheck.DoesNotThrowAsync(null!, "t"));

		// Assert
		Assert.Equal("action", thrown.ParamName);
	}

	#endregion

	#region The exception types

	/// <summary>
	/// Verifies that the violation exception keeps the message and the inner exception it was built with, and has a constructor without arguments.
	/// </summary>
	[Fact]
	public void ContractViolationException_BuiltWithEachConstructor_KeepsItsArguments()
	{
		// Arrange
		InvalidOperationException inner = new("inner");

		// Act
		ContractViolationException plain = new();
		ContractViolationException withMessage = new("message");
		ContractViolationException withInner = new("message", inner);

		// Assert
		Assert.Null(plain.InnerException);
		Assert.Equal("message", withMessage.Message);
		Assert.Equal("message", withInner.Message);
		Assert.Same(inner, withInner.InnerException);
	}

	/// <summary>
	/// Verifies that the not-applicable exception keeps the reason and the inner exception it was built with, and has a constructor without arguments.
	/// </summary>
	[Fact]
	public void ContractNotApplicableException_BuiltWithEachConstructor_KeepsItsArguments()
	{
		// Arrange
		InvalidOperationException inner = new("inner");

		// Act
		ContractNotApplicableException plain = new();
		ContractNotApplicableException withReason = new("reason");
		ContractNotApplicableException withReasonAndInner = new("reason", inner);

		// Assert
		Assert.Null(plain.InnerException);
		Assert.Equal("reason", withReason.Message);
		Assert.Equal("reason", withReasonAndInner.Message);
		Assert.Same(inner, withReasonAndInner.InnerException);
	}

	#endregion

	// An object whose text is missing, which a message names by its type.
	private sealed class WithoutText
	{
		public override string? ToString() => null;
	}
}
