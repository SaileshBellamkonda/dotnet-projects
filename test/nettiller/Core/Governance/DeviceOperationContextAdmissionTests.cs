// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the admission slot of <see cref="DeviceOperationContext"/>: the question that a call asks of the session write gate before anything else of it is asked. A call counts as admitted only after the gate allowed it, so a
/// refusal, a failure or a cancellation leaves it to be asked again, and an allowance is final for the rest of the call.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOperationContextAdmissionTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceOperationContext Create() => new(DeviceOperationKind.TransferFile, "sw01.example.test", 22, "linux", "sw01.example.test:22");

	/// <summary>
	/// Verifies that the context refuses a question that is <see langword="null"/>.
	/// </summary>
	[Fact]
	public void RequireAdmission_WithNull_Throws()
	{
		// Arrange
		DeviceOperationContext context = Create();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => context.RequireAdmission(null!));
	}

	/// <summary>
	/// Verifies that a call that set no question is admitted at once, as often as it is asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AdmitAsync_WithNoQuestion_CompletesAtOnce()
	{
		// Arrange
		DeviceOperationContext context = Create();

		// Act
		ValueTask first = context.AdmitAsync(Ct);
		ValueTask second = context.AdmitAsync(Ct);

		// Assert
		Assert.True(first.IsCompletedSuccessfully);
		Assert.True(second.IsCompletedSuccessfully);
		await first;
		await second;
	}

	/// <summary>
	/// Verifies that the question is run once with the token of the caller, and that the call is admitted for good once it returned: the next callers complete at once and the question is not asked again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AdmitAsync_RunsTheQuestionOnce_AndCompletesAtOnceAfterwards()
	{
		// Arrange
		DeviceOperationContext context = Create();
		int asked = 0;
		CancellationToken seen = default;
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		context.RequireAdmission(
			token =>
			{
				asked++;
				seen = token;
				return ValueTask.CompletedTask;
			});

		// Act
		await context.AdmitAsync(source.Token);
		ValueTask second = context.AdmitAsync(Ct);
		ValueTask third = context.AdmitAsync(Ct);

		// Assert
		Assert.Equal(1, asked);
		Assert.Equal(source.Token, seen);
		Assert.True(second.IsCompletedSuccessfully);
		Assert.True(third.IsCompletedSuccessfully);
		Assert.Equal(1, asked);
	}

	/// <summary>
	/// Verifies that a question that has not answered yet does not admit the call: the call is admitted when the question returns, and not before.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AdmitAsync_WhileTheQuestionIsPending_DoesNotCompleteUntilItReturns()
	{
		// Arrange
		DeviceOperationContext context = Create();
		TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int asked = 0;
		context.RequireAdmission(
			_ =>
			{
				asked++;
				return new ValueTask(answer.Task);
			});

		// Act
		ValueTask pending = context.AdmitAsync(Ct);

		// Assert
		Assert.False(pending.IsCompleted);
		_ = answer.TrySetResult();
		await pending;
		await context.AdmitAsync(Ct);
		Assert.Equal(1, asked);
	}

	/// <summary>
	/// Verifies that a question that throws leaves the call un-admitted, whatever it throws (a refusal, a failure, a cancellation): the exception reaches the caller, and every later caller asks the question again until it returns,
	/// after which the call is admitted for good.
	/// </summary>
	/// <param name="failure">What the question throws: <c>refusal</c>, <c>failure</c> or <c>cancellation</c>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("refusal")]
	[InlineData("failure")]
	[InlineData("cancellation")]
	public async Task AdmitAsync_WhenTheQuestionThrows_LeavesTheCallUnadmitted_SoItIsAskedAgain(string failure)
	{
		// Arrange
		DeviceOperationContext context = Create();
		int asked = 0;
		context.RequireAdmission(
			_ =>
			{
				asked++;
				if (asked > 2)
				{
					return ValueTask.CompletedTask;
				}

				return ValueTask.FromException(failure switch
				{
					"refusal" => new DeviceUnsupportedException("refused"),
					"failure" => new InvalidOperationException("failed"),
					_ => new OperationCanceledException("canceled"),
				});
			});

		// Act and Assert
		Exception first = await Assert.ThrowsAnyAsync<Exception>(async () => await context.AdmitAsync(Ct));
		Exception second = await Assert.ThrowsAnyAsync<Exception>(async () => await context.AdmitAsync(Ct));
		Assert.Equal(first.GetType(), second.GetType());
		Assert.Equal(2, asked);

		await context.AdmitAsync(Ct);
		Assert.Equal(3, asked);

		await context.AdmitAsync(Ct);
		Assert.Equal(3, asked);
	}

	/// <summary>
	/// Verifies that a question that is set again after the call was admitted is asked in its turn: the admission is the one of the question that returned, and a new question has not been answered.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AdmitAsync_AfterANewQuestionIsSet_AsksTheNewQuestion()
	{
		// Arrange
		DeviceOperationContext context = Create();
		List<string> asked = [];
		context.RequireAdmission(
			_ =>
			{
				asked.Add("first");
				return ValueTask.CompletedTask;
			});
		await context.AdmitAsync(Ct);
		context.RequireAdmission(
			_ =>
			{
				asked.Add("second");
				return ValueTask.CompletedTask;
			});

		// Act
		await context.AdmitAsync(Ct);
		await context.AdmitAsync(Ct);

		// Assert
		Assert.Equal(["first", "second"], asked);
	}
}
