// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of a commit whose reply is judged, or watched for a question, by a pattern that runs out of match time.
/// </summary>
/// <remarks>
/// <para>
/// A pattern that uses a lookaround cannot run on the linear-time engine, so it is evaluated by the backtracking engine with the match timeout of the session (5 seconds). The pattern of these tests is the textbook
/// nested quantifier behind a lookahead, which never ends on a reply that holds a long run of the letter followed by anything else, so each test spends one whole timeout of the real clock.
/// </para>
/// <para>
/// The match timeout is fixed at 5 seconds and the clock of a regular expression is the real one, so these tests cannot run on the manual clock. The class is marked <c>Slow</c> so that a developer can leave it out of a
/// local run (<c>--filter-not-trait Category=Slow</c>); the hermetic step of the project does not filter that category, so it still runs in CI.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Slow")]
public sealed class CommitPatternTimeoutTests
{
	private const string DEVICE_TYPE = "slow_pattern";

	private const string SLOW_PATTERN = "(?=a)(a+)+$";

	private const string UNKNOWN_MESSAGE_START = "The commit was sent, but a regular expression took too long to evaluate on its reply, so it may or may not have been applied.";

	private static readonly string _slowReply = new string('a', 40) + "!";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	private static CommitPlan Plan(IReadOnlyList<string> successPatterns, IReadOnlyList<CommitQuestion>? questions = null) =>
		new() { Line = "commit", Timeout = TimeSpan.FromSeconds(30), SuccessPatterns = successPatterns, Questions = questions ?? [] };

	private async Task<DeviceSession> OpenAsync(CandidateDevice device, CommitPlan plan, IReadOnlyList<ErrorPattern>? errors = null)
	{
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with { Name = DEVICE_TYPE };
		if (errors is not null)
		{
			descriptor = descriptor with { ErrorPatterns = errors };
		}

		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add(DEVICE_TYPE, () => new PlanDriver(descriptor, plan)).Build();
		return await TestSessions.OpenAsync(device.Transport, TestSessions.Options(DEVICE_TYPE, _time, driverRegistry: registry));
	}

	private static void AssertUnknownOutcome(Exception? failure, CandidateDevice device)
	{
		DeviceCommitOutcomeUnknownException unknown = Assert.IsType<DeviceCommitOutcomeUnknownException>(failure);
		Assert.False(unknown.CommitConfirmed);
		Assert.StartsWith(UNKNOWN_MESSAGE_START, unknown.Message, StringComparison.Ordinal);
		DeviceReadException read = Assert.IsType<DeviceReadException>(unknown.InnerException);
		Assert.IsType<RegexMatchTimeoutException>(read.InnerException);

		// The commit line is on the device, and nothing was done about it: no second commit, no discard.
		Assert.Equal(["commit"], device.Commits);
		Assert.Equal(0, device.Discards);
	}

	/// <summary>
	/// Verifies that a success pattern that runs out of match time leaves the outcome unknown, also when a pattern listed after it matches the reply: a timeout is never a success, and the commit line is already on the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenASuccessPatternRunsOutOfMatchTime_IsAnUnknownOutcome()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitReply = _slowReply };
		await using DeviceSession session = await OpenAsync(device, Plan([SLOW_PATTERN, "a+!"]));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		AssertUnknownOutcome(failure, device);
	}

	/// <summary>
	/// Verifies that a commit error pattern of the platform that runs out of match time leaves the outcome unknown: the reply that holds a success marker is not judged a success when the errors could not be looked for.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenACommitErrorPatternRunsOutOfMatchTime_IsAnUnknownOutcome()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitReply = _slowReply };
		ErrorPattern slow = new() { Pattern = SLOW_PATTERN, Scope = ErrorScope.Commit, Origin = PatternOrigin.Capture, Source = "the scripted test device" };
		await using DeviceSession session = await OpenAsync(device, Plan(["a+!"]), [slow]);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		AssertUnknownOutcome(failure, device);
	}

	/// <summary>
	/// Verifies that a question pattern that runs out of match time while the reply is read leaves the outcome unknown, and says that it was a pattern and not the channel that failed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenAQuestionPatternRunsOutOfMatchTime_IsAnUnknownOutcome()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitReply = _slowReply };
		await using DeviceSession session = await OpenAsync(device, Plan(["a+!"], [new CommitQuestion { Pattern = SLOW_PATTERN, Answer = "y" }]));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		AssertUnknownOutcome(failure, device);
		Assert.Empty(device.Answers);
	}

	/// <summary>
	/// Verifies that a check, which applies nothing, stays a plain read failure when its success pattern runs out of match time.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenTheSuccessPatternOfACheckRunsOutOfMatchTime_IsAPlainReadFailure()
	{
		// Arrange
		CandidateDevice device = new(_time) { CheckReply = _slowReply };
		await using DeviceSession session = await OpenAsync(device, new CommitPlan { Line = "commit check", Variant = CommitVariant.Check, Timeout = TimeSpan.FromSeconds(30), SuccessPatterns = [SLOW_PATTERN] });

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		DeviceReadException read = Assert.IsType<DeviceReadException>(failure);
		Assert.Equal("Regular expression evaluation timed out.", read.Message);
		Assert.IsType<RegexMatchTimeoutException>(read.InnerException);
		Assert.Empty(device.Commits);
	}

	private sealed class PlanDriver(PlatformDescriptor descriptor, CommitPlan plan) : DeviceDriver(descriptor)
	{
		protected internal override ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken) =>
			CommitPlanAsync(context, plan, cancellationToken);
	}
}
