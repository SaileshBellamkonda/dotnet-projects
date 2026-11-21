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
public sealed class ContractCheckTests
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

	#region Text and bytes

	/// <summary>
	/// Verifies that <see cref="ContractCheck.EqualText"/> reports the index where two texts first differ, both lengths and an excerpt of each, and that an equal pair passes.
	/// </summary>
	[Theory]
	[InlineData("abcdef", "abXdef", "t: the texts differ at index 2 (expected length 6, actual length 6): expected \"abcdef\" but was \"abXdef\".")]
	[InlineData("ab", "abc", "t: the texts differ at index 2 (expected length 2, actual length 3): expected \"ab\" but was \"abc\".")]
	[InlineData("abc", "ab", "t: the texts differ at index 2 (expected length 3, actual length 2): expected \"abc\" but was \"ab\".")]
	[InlineData("same", "same", null)]
	public void EqualText_WithTwoTexts_ReportsWhereTheyFirstDiffer(string expected, string actual, string? message)
	{
		// Arrange / Act
		ContractViolationException? thrown = Record.Exception(() => ContractCheck.EqualText(expected, actual, "t")) as ContractViolationException;

		// Assert
		Assert.Equal(message, thrown?.Message);
	}

	/// <summary>
	/// Verifies that a text in a message has its control characters escaped: carriage return, line feed, tab, escape, and any other character below the space as four hexadecimal digits.
	/// </summary>
	[Fact]
	public void EqualText_WithControlCharacters_EscapesThemInTheMessage()
	{
		// Arrange
		string controls = "a\r\n\t\u001b\u0001";

		// Act
		ContractViolationException escaped = Assert.Throws<ContractViolationException>(() => ContractCheck.EqualText(controls, "a", "t"));

		// Assert
		Assert.Equal("t: the texts differ at index 1 (expected length 6, actual length 1): expected \"a\\r\\n\\t\\e\\u0001\" but was \"a\".", escaped.Message);
	}

	/// <summary>
	/// Verifies that an excerpt starts ten characters before the first difference.
	/// </summary>
	[Fact]
	public void EqualText_WithALongCommonPrefix_StartsTheExcerptTenCharactersBeforeTheFirstDifference()
	{
		// Arrange
		string expected = new string('x', 100) + "!";
		string actual = new string('x', 100) + "?";

		// Act
		ContractViolationException thrown = Assert.Throws<ContractViolationException>(() => ContractCheck.EqualText(expected, actual, "t"));

		// Assert
		Assert.Equal("t: the texts differ at index 100 (expected length 101, actual length 101): expected \"" + new string('x', 10) + "!\" but was \"" + new string('x', 10) + "?\".", thrown.Message);
	}

	/// <summary>
	/// Verifies that an excerpt holds at most eighty characters, however much text follows the first difference.
	/// </summary>
	[Fact]
	public void EqualText_WithALongTextAfterTheFirstDifference_CutsTheExcerptAtEightyCharacters()
	{
		// Arrange
		string expected = "aaaaa" + new string('b', 100);
		string actual = "aaaaa" + new string('c', 100);

		// Act
		ContractViolationException thrown = Assert.Throws<ContractViolationException>(() => ContractCheck.EqualText(expected, actual, "t"));

		// Assert
		Assert.Equal("t: the texts differ at index 5 (expected length 105, actual length 105): expected \"aaaaa" + new string('b', 75) + "\" but was \"aaaaa" + new string('c', 75) + "\".", thrown.Message);
	}

	/// <summary>
	/// Verifies that a value of exactly eighty characters is described whole, and that one of more than eighty is cut after the eightieth and followed by three dots.
	/// </summary>
	[Theory]
	[InlineData(80, 80, "")]
	[InlineData(81, 80, "...")]
	[InlineData(90, 80, "...")]
	public void Describe_OfATextOfAGivenLength_CutsItOnlyAfterEightyCharacters(int length, int kept, string suffix)
	{
		// Arrange
		string text = new('y', length);

		// Act
		string described = ContractCheck.Describe(text);

		// Assert
		Assert.Equal("\"" + new string('y', kept) + suffix + "\"", described);
	}

	/// <summary>
	/// Verifies how <see cref="ContractCheck.Describe"/> writes a missing value, a number (culture independent) and an object whose text is missing, which is named by its type.
	/// </summary>
	[Fact]
	public void Describe_OfNullNumbersAndObjects_UsesTheInvariantCultureAndTheTypeName()
	{
		// Arrange
		CultureInfo before = CultureInfo.CurrentCulture;
		CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

		try
		{
			// Act
			string missing = ContractCheck.Describe(null);
			string number = ContractCheck.Describe(1.5);
			string other = ContractCheck.Describe(new object());
			string withoutText = ContractCheck.Describe(new WithoutText());

			// Assert
			Assert.Equal("null", missing);
			Assert.Equal("1.5", number);
			Assert.Equal("System.Object", other);
			Assert.Equal("WithoutText", withoutText);
		}
		finally
		{
			CultureInfo.CurrentCulture = before;
		}
	}

	/// <summary>Gets the rows of the byte sequence theory: the two sequences and the message that the comparison gives, or <see langword="null"/> when they are equal.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<byte[], byte[], string?> ByteRows() => new()
	{
		{ [1, 2, 3], [1, 9, 3], "b: the bytes differ at index 1 (expected length 3, actual length 3)." },
		{ [1, 2], [1, 2, 3], "b: the bytes differ at index 2 (expected length 2, actual length 3)." },
		{ [1, 2, 3], [1, 2, 3], null },
	};

	/// <summary>
	/// Verifies that <see cref="ContractCheck.EqualBytes"/> reports the first index that differs and both lengths, and passes for equal sequences.
	/// </summary>
	[Theory]
	[MemberData(nameof(ByteRows))]
	public void EqualBytes_WithTwoSequences_ReportsWhereTheyFirstDiffer(byte[] expected, byte[] actual, string? message)
	{
		// Arrange / Act
		ContractViolationException? thrown = Record.Exception(() => ContractCheck.EqualBytes(expected, actual, "b")) as ContractViolationException;

		// Assert
		Assert.Equal(message, thrown?.Message);
	}

	#endregion

	#region Null and time

	/// <summary>
	/// Verifies that <see cref="ContractCheck.NotNull{T}"/> returns the value it was given.
	/// </summary>
	[Fact]
	public void NotNull_WithAValue_ReturnsIt()
	{
		// Arrange
		string value = "kept";

		// Act
		string returned = ContractCheck.NotNull(value, "the value");

		// Assert
		Assert.Same(value, returned);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.NotNull{T}"/> throws, with the subject, for a missing value.
	/// </summary>
	[Fact]
	public void NotNull_WithNull_ThrowsWithTheSubject()
	{
		// Arrange / Act
		ContractViolationException thrown = Assert.Throws<ContractViolationException>(() => ContractCheck.NotNull<string>(null, "the transcript"));

		// Assert
		Assert.Equal("the transcript: expected a value but was null.", thrown.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Null"/> passes for a missing value and describes the value it found otherwise.
	/// </summary>
	[Fact]
	public void Null_WithAValueAndWithNull_ThrowsOrPasses()
	{
		// Arrange / Act
		ContractCheck.Null(null, "the fence");
		ContractViolationException thrown = Assert.Throws<ContractViolationException>(() => ContractCheck.Null("left over", "the fence"));

		// Assert
		Assert.Equal("the fence: expected null but was \"left over\".", thrown.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Within"/> allows only a time that is shorter than the bound: a time equal to the bound is a violation, and the message gives both in milliseconds.
	/// </summary>
	[Theory]
	[InlineData(99, 100, null)]
	[InlineData(100, 100, "call: took 100 ms, the contract allows less than 100 ms.")]
	[InlineData(150, 100, "call: took 150 ms, the contract allows less than 100 ms.")]
	public void Within_WithATimeAndABound_AllowsOnlyLessThanTheBound(int elapsedMilliseconds, int boundMilliseconds, string? message)
	{
		// Arrange / Act
		ContractViolationException? thrown = Record.Exception(() => ContractCheck.Within(TimeSpan.FromMilliseconds(elapsedMilliseconds), TimeSpan.FromMilliseconds(boundMilliseconds), "call")) as ContractViolationException;

		// Assert
		Assert.Equal(message, thrown?.Message);
	}

	#endregion

	#region Bounded waits

	/// <summary>
	/// Verifies that <see cref="ContractCheck.CompletesWithinAsync(Task, TimeSpan, string, CancellationToken)"/> returns for a task that has completed.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsync_OfACompletedTask_Returns()
	{
		// Arrange / Act
		Task completion = ContractCheck.CompletesWithinAsync(Task.CompletedTask, _generous, "done", TestContext.Current.CancellationToken);
		await completion;

		// Assert
		Assert.True(completion.IsCompletedSuccessfully);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.CompletesWithinAsync(Task, TimeSpan, string, CancellationToken)"/> passes the exception of a faulted task on unchanged, also when that exception is a timeout of the task itself.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsync_OfAFaultedTask_PropagatesItsOwnException()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Act
		InvalidOperationException faulted = await Assert.ThrowsAsync<InvalidOperationException>(() => ContractCheck.CompletesWithinAsync(Task.FromException(new InvalidOperationException("boom")), _generous, "faulted", cancellationToken));
		TimeoutException ownTimeout = await Assert.ThrowsAsync<TimeoutException>(() => ContractCheck.CompletesWithinAsync(Task.FromException(new TimeoutException("its own")), _generous, "faulted", cancellationToken));

		// Assert
		Assert.Equal("boom", faulted.Message);
		Assert.Equal("its own", ownTimeout.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.CompletesWithinAsync(Task, TimeSpan, string, CancellationToken)"/> fails with the bound when the task does not complete, and keeps the timeout as the inner exception.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsync_OfATaskThatNeverCompletes_FailsWithTheBound()
	{
		// Arrange
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		ContractViolationException hung = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.CompletesWithinAsync(never.Task, _hang, "the wait", TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("the wait: did not complete within 40 ms.", hung.Message);
		Assert.IsType<TimeoutException>(hung.InnerException);
	}

	/// <summary>
	/// Verifies that the token that <see cref="ContractCheck.CompletesWithinAsync(Task, TimeSpan, string, CancellationToken)"/> receives abandons the wait: a cancelled token ends it with a cancellation, not with the bound.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsync_WithACancelledToken_EndsTheWaitWithACancellation()
	{
		// Arrange
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act
		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ContractCheck.CompletesWithinAsync(never.Task, _hang, "the wait", cancelled.Token));

		// Assert
		Assert.Equal(cancelled.Token, thrown.CancellationToken);
	}

	/// <summary>
	/// Verifies that the generic <see cref="ContractCheck.CompletesWithinAsync{T}"/> returns the result of the task.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsyncOfT_OfACompletedTask_ReturnsTheResult()
	{
		// Arrange / Act
		int result = await ContractCheck.CompletesWithinAsync(Task.FromResult(42), _generous, "answer", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(42, result);
	}

	/// <summary>
	/// Verifies that the generic <see cref="ContractCheck.CompletesWithinAsync{T}"/> passes the exception of a faulted task on unchanged, also when that exception is a timeout of the task itself.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsyncOfT_OfAFaultedTask_PropagatesItsOwnException()
	{
		// Arrange / Act
		TimeoutException ownTimeout = await Assert.ThrowsAsync<TimeoutException>(() => ContractCheck.CompletesWithinAsync(Task.FromException<int>(new TimeoutException("its own")), _generous, "faulted", TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("its own", ownTimeout.Message);
	}

	/// <summary>
	/// Verifies that the generic <see cref="ContractCheck.CompletesWithinAsync{T}"/> fails with the bound when the task does not complete.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsyncOfT_OfATaskThatNeverCompletes_FailsWithTheBound()
	{
		// Arrange
		TaskCompletionSource<int> never = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		ContractViolationException hung = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.CompletesWithinAsync(never.Task, _hang, "the answer", TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("the answer: did not complete within 40 ms.", hung.Message);
	}

	/// <summary>
	/// Verifies that the token that the generic <see cref="ContractCheck.CompletesWithinAsync{T}"/> receives abandons the wait: a cancelled token ends it with a cancellation, not with the bound.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsyncOfT_WithACancelledToken_EndsTheWaitWithACancellation()
	{
		// Arrange
		TaskCompletionSource<int> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act
		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ContractCheck.CompletesWithinAsync(never.Task, _hang, "the wait", cancelled.Token));

		// Assert
		Assert.Equal(cancelled.Token, thrown.CancellationToken);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ReturnsWithinAsync"/> passes for a call that returns, and runs it off the calling thread.
	/// </summary>
	[Fact]
	public async Task ReturnsWithinAsync_OfACallThatReturns_Passes()
	{
		// Arrange
		bool ran = false;

		// Act
		await ContractCheck.ReturnsWithinAsync(() => ran = true, _generous, "quick", TestContext.Current.CancellationToken);

		// Assert
		Assert.True(ran);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ReturnsWithinAsync"/> fails with the bound for a call that blocks.
	/// </summary>
	[Fact]
	public async Task ReturnsWithinAsync_OfACallThatBlocks_FailsWithTheBound()
	{
		// Arrange
		using ManualResetEventSlim release = new(false);

		// Act
		ContractViolationException blocked = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.ReturnsWithinAsync(() => release.Wait(TimeSpan.FromSeconds(30)), _hang, "the call", TestContext.Current.CancellationToken));
		release.Set();

		// Assert
		Assert.Equal("the call: did not complete within 40 ms.", blocked.Message);
	}

	#endregion

	#region Expected exceptions

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsAsync{TException}"/> returns an exception of the type or of a derived type, whether the call throws through its task or at once.
	/// </summary>
	[Fact]
	public async Task ThrowsAsync_WithTheExpectedType_ReturnsTheException()
	{
		// Arrange / Act
		ArgumentException derived = await ContractCheck.ThrowsAsync<ArgumentException>(() => Task.FromException(new ArgumentNullException("p")), "derived");
		ArgumentException synchronous = await ContractCheck.ThrowsAsync<ArgumentException>(static () => throw new ArgumentException("at once"), "synchronous");

		// Assert
		Assert.IsType<ArgumentNullException>(derived);
		Assert.Equal("at once", synchronous.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsAsync{TException}"/> names both types when another type is thrown, and says that nothing was thrown when the call returns.
	/// </summary>
	[Fact]
	public async Task ThrowsAsync_WithAnotherTypeAndWithNothing_NamesWhatHappened()
	{
		// Arrange
		InvalidOperationException other = new("other");

		// Act
		ContractViolationException wrongType = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.ThrowsAsync<ArgumentException>(() => Task.FromException(other), "the call"));
		ContractViolationException nothing = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.ThrowsAsync<ArgumentException>(static () => Task.CompletedTask, "the call"));

		// Assert
		Assert.Equal("the call: expected ArgumentException but InvalidOperationException was thrown.", wrongType.Message);
		Assert.Same(other, wrongType.InnerException);
		Assert.Equal("the call: expected ArgumentException but nothing was thrown.", nothing.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsWithinAsync{TException}"/> returns the exception when the call throws in time.
	/// </summary>
	[Fact]
	public async Task ThrowsWithinAsync_OfACallThatThrows_ReturnsTheException()
	{
		// Arrange / Act
		InvalidOperationException thrown = await ContractCheck.ThrowsWithinAsync<InvalidOperationException>(static () => Task.FromException(new InvalidOperationException("late")), _generous, "the call", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("late", thrown.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsWithinAsync{TException}"/> fails with the bound when the call hangs.
	/// </summary>
	[Fact]
	public async Task ThrowsWithinAsync_OfACallThatHangs_FailsWithTheBound()
	{
		// Arrange
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		ContractViolationException hung = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.ThrowsWithinAsync<InvalidOperationException>(() => never.Task, _hang, "the hanging call", TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("the hanging call: did not complete within 40 ms.", hung.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsAnyAsync"/> returns whatever was thrown, and fails when nothing was.
	/// </summary>
	[Fact]
	public async Task ThrowsAnyAsync_WithAThrowingAndANormalCall_ReturnsOrFails()
	{
		// Arrange / Act
		Exception thrown = await ContractCheck.ThrowsAnyAsync(static () => Task.FromException(new FormatException("any")), "the call");
		ContractViolationException nothing = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.ThrowsAnyAsync(static () => Task.CompletedTask, "the call"));

		// Assert
		Assert.Equal("any", thrown.Message);
		Assert.Equal("the call: expected an exception but nothing was thrown.", nothing.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsAnyWithinAsync"/> returns whatever was thrown in time, and fails with the bound when the call hangs.
	/// </summary>
	[Fact]
	public async Task ThrowsAnyWithinAsync_WithAThrowingAndAHangingCall_ReturnsOrFailsWithTheBound()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		Exception thrownInTime = await ContractCheck.ThrowsAnyWithinAsync(static () => Task.FromException(new FormatException("in time")), _generous, "the call", cancellationToken);
		ContractViolationException hung = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.ThrowsAnyWithinAsync(() => never.Task, _hang, "the hanging call", cancellationToken));

		// Assert
		Assert.Equal("in time", thrownInTime.Message);
		Assert.Equal("the hanging call: did not complete within 40 ms.", hung.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Throws{TException}"/> returns an exception of the type or of a derived type.
	/// </summary>
	[Fact]
	public void Throws_WithTheExpectedType_ReturnsTheException()
	{
		// Arrange / Act
		ArgumentException derived = ContractCheck.Throws<ArgumentException>(static () => throw new ArgumentNullException("p"), "derived");

		// Assert
		Assert.IsType<ArgumentNullException>(derived);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Throws{TException}"/> names both types when another type is thrown, and says that nothing was thrown when the call returns.
	/// </summary>
	[Fact]
	public void Throws_WithAnotherTypeAndWithNothing_NamesWhatHappened()
	{
		// Arrange
		InvalidOperationException other = new("other");

		// Act
		ContractViolationException wrongType = Assert.Throws<ContractViolationException>(() => ContractCheck.Throws<ArgumentException>(() => throw other, "the call"));
		ContractViolationException nothing = Assert.Throws<ContractViolationException>(static () => ContractCheck.Throws<ArgumentException>(static () => { }, "the call"));

		// Assert
		Assert.Equal("the call: expected ArgumentException but InvalidOperationException was thrown.", wrongType.Message);
		Assert.Same(other, wrongType.InnerException);
		Assert.Equal("the call: expected ArgumentException but nothing was thrown.", nothing.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.DoesNotThrowAsync"/> passes for a call that completes and turns any other exception into a violation that names its type.
	/// </summary>
	[Fact]
	public async Task DoesNotThrowAsync_OfCompletingAndThrowingCalls_WrapsTheForeignException()
	{
		// Arrange
		InvalidOperationException foreign = new("foreign");

		// Act
		await ContractCheck.DoesNotThrowAsync(static () => Task.CompletedTask, "quiet");
		ContractViolationException wrapped = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.DoesNotThrowAsync(() => Task.FromException(foreign), "the call"));

		// Assert
		Assert.Equal("the call: expected to complete but InvalidOperationException was thrown.", wrapped.Message);
		Assert.Same(foreign, wrapped.InnerException);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.DoesNotThrowAsync"/> leaves a violation or a not-applicable ending of the call itself as it is.
	/// </summary>
	[Fact]
	public async Task DoesNotThrowAsync_OfACallThatEndsTheScenario_LeavesTheEndingAsItIs()
	{
		// Arrange
		ContractViolationException violation = new("inner violation");
		ContractNotApplicableException notApplicable = new("inner reason");

		// Act
		ContractViolationException sameViolation = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.DoesNotThrowAsync(() => Task.FromException(violation), "the call"));
		ContractNotApplicableException sameReason = await Assert.ThrowsAsync<ContractNotApplicableException>(() => ContractCheck.DoesNotThrowAsync(() => Task.FromException(notApplicable), "the call"));

		// Assert
		Assert.Same(violation, sameViolation);
		Assert.Same(notApplicable, sameReason);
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
