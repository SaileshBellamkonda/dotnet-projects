// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of a driver that builds its own commit plan and runs it through the engine of the base class.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CommitPlanTests
{
	private const string DEVICE_TYPE = "own_plan";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	private Task<DeviceSession> OpenAsync(VyosScript device, CommitPlan plan) => OpenAsync(device.Attach(_time), plan);

	private async Task<DeviceSession> OpenAsync(ScriptedDeviceTransport transport, CommitPlan plan)
	{
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add(DEVICE_TYPE, () => new OwnPlanDriver(plan)).Build();
		return await TestSessions.OpenAsync(transport, TestSessions.Options(DEVICE_TYPE, _time, driverRegistry: registry));
	}

	/// <summary>
	/// Verifies that the line of a plan the driver built is the line that is written, and that the engine enters the configuration mode first and judges the reply with the markers of the plan.
	/// </summary>
	[Fact]
	public async Task CommitPlanAsync_WithAPlanOfTheDriver_WritesItsLineInConfigurationMode()
	{
		// Arrange
		VyosScript device = new();
		await using DeviceSession session = await OpenAsync(device, new CommitPlan { Line = "commit comment \"own plan\"", Timeout = TimeSpan.FromSeconds(30), SuccessPatterns = ["No configuration changes to commit"] });

		// Act
		_ = await session.CommitAsync(cancellationToken: Token);

		// Assert
		Assert.Equal(["commit comment \"own plan\""], device.Commits);
	}

	/// <summary>
	/// Verifies that a reply that holds none of the markers of the plan is a failed commit, the same judgment as for a plan built from the descriptor.
	/// </summary>
	[Fact]
	public async Task CommitPlanAsync_WhenTheReplyHoldsNoMarkerOfThePlan_FailsTheCommit()
	{
		// Arrange
		VyosScript device = new();
		await using DeviceSession session = await OpenAsync(device, new CommitPlan { Line = "commit", Timeout = TimeSpan.FromSeconds(30), SuccessPatterns = ["never printed"] });

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		Assert.Equal("The commit failed; the device did not report success.", failure.Message);
	}

	/// <summary>
	/// Verifies that a prompt that does not return after the mode was left inside the commit is an unknown outcome that is not confirmed, and not a prompt failure that a caller would retry: the commit line is
	/// on the device.
	/// </summary>
	[Fact]
	public async Task CommitPlanAsync_WhenThePromptDoesNotReturnAfterLeavingTheMode_IsAnUnknownOutcome()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
		transport.Responder = data => device.Commits.Count > 0 && data.TrimEnd('\r', '\n') is "exit" or "" ? [] : inner?.Invoke(data);
		await using DeviceSession session = await OpenAsync(transport, new CommitPlan { Line = "commit", Timeout = TimeSpan.FromSeconds(30), SuccessPatterns = ["No configuration changes to commit"], LeavesMode = true });

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		Assert.False(failure.CommitConfirmed);
		Assert.IsType<DevicePromptNotFoundException>(failure.InnerException);
		Assert.Single(device.Commits);
	}

	/// <summary>
	/// Verifies that a time that is not positive is refused where it is assigned, by an object initializer, by a copy of a plan and by <c>PlanOf</c>, and that the shortest positive time is accepted.
	/// </summary>
	/// <param name="ticks">The time of the plan, in ticks.</param>
	/// <param name="refused">Whether the time is refused.</param>
	[Theory]
	[InlineData(0L, true)]
	[InlineData(-1L, true)]
	[InlineData(-10_000_000L, true)]
	[InlineData(1L, false)]
	public void Timeout_ThatIsNotPositive_IsRefusedWhereItIsAssigned(long ticks, bool refused)
	{
		// Arrange
		TimeSpan timeout = TimeSpan.FromTicks(ticks);
		CommitPlan valid = new() { Line = "commit", Timeout = TimeSpan.FromSeconds(30) };

		// Act
		Exception?[] failures =
		[
			Record.Exception(() => _ = new CommitPlan { Line = "commit", Timeout = timeout }),
			Record.Exception(() => _ = valid with { Timeout = timeout }),
			Record.Exception(() => _ = ZeroWaitDriver.BuildPlan(timeout)),
		];

		// Assert
		Assert.All(
			failures,
			failure =>
			{
				if (refused)
				{
					Assert.Equal("Timeout", Assert.IsType<ArgumentOutOfRangeException>(failure).ParamName);
				}
				else
				{
					Assert.Null(failure);
				}
			});
	}

	/// <summary>
	/// Verifies that a driver that hands the zero wait of a request to its plan as it is, which asks for a wait without a limit, is refused before anything is sent: the device receives no line, neither the one that enters the configuration mode
	/// nor the commit.
	/// </summary>
	/// <param name="usesPlanOf">Whether the driver builds its plan with <c>PlanOf</c> rather than with an object initializer.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CommitAsync_WhenThePlanOfTheDriverHasNoPositiveTime_IsRefusedBeforeAnythingIsSent(bool usesPlanOf)
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add(DEVICE_TYPE, () => new ZeroWaitDriver(usesPlanOf)).Build();
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options(DEVICE_TYPE, _time, driverRegistry: registry));
		int sentByTheLogin = transport.Writes.Count;

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(null, TimeSpan.Zero, Token));

		// Assert
		Assert.Equal([], transport.Writes.Skip(sentByTheLogin));
		Assert.Empty(device.Commits);
		Assert.Equal("Timeout", Assert.IsType<ArgumentOutOfRangeException>(failure).ParamName);
	}

	/// <summary>
	/// Verifies that a commit line that the engine could not write as a commit, one that is <see langword="null"/>, blank, or not one line of printable text, is refused where it is assigned, by an object initializer, by a copy of a plan and by
	/// <c>PlanOf</c>, with a message that does not quote the line, and that a line with a tab or with a trailing line break is accepted.
	/// </summary>
	/// <param name="line">The line.</param>
	/// <param name="refused">Whether the line is refused.</param>
	[Theory]
	[InlineData(null, true)]
	[InlineData("", true)]
	[InlineData("   ", true)]
	[InlineData("\t", true)]
	[InlineData("\r\n", true)]
	[InlineData("commit\nsentinel", true)]
	[InlineData("commit\rsentinel", true)]
	[InlineData("commit sentinel\0", true)]
	[InlineData("commit sentinel\u0003", true)]
	[InlineData("commit\u001bsentinel", true)]
	[InlineData("commit sentinel\u007f", true)]
	[InlineData("commit\u0085sentinel", true)]
	[InlineData("commit", false)]
	[InlineData("commit\r\n", false)]
	[InlineData("commit comment \"a\tb\"", false)]
	public void Line_ThatCannotBeWrittenAsACommit_IsRefusedWhereItIsAssigned(string? line, bool refused)
	{
		// Arrange
		CommitPlan valid = new() { Line = "commit", Timeout = TimeSpan.FromSeconds(30) };

		// Act
		Exception?[] failures =
		[
			Record.Exception(() => _ = new CommitPlan { Line = line!, Timeout = TimeSpan.FromSeconds(30) }),
			Record.Exception(() => _ = valid with { Line = line! }),
			Record.Exception(() => _ = ZeroWaitDriver.BuildPlanOfLine(line!)),
		];

		// Assert
		Assert.All(
			failures,
			failure =>
			{
				if (!refused)
				{
					Assert.Null(failure);
					return;
				}

				ArgumentException refusal = Assert.IsAssignableFrom<ArgumentException>(failure);
				Assert.Equal(line is null ? typeof(ArgumentNullException) : typeof(ArgumentException), refusal.GetType());

				// PlanOf refuses a line that is null under the name of its parameter, which differs from the name of the member in its first letter only.
				Assert.Equal("Line", refusal.ParamName, ignoreCase: true);
				Assert.DoesNotContain("sentinel", refusal.Message, StringComparison.Ordinal);
			});
	}

	/// <summary>
	/// Verifies that a driver whose plan holds a line that cannot be written as a commit is refused before anything is sent: the device receives no line, neither the one that enters the configuration mode nor an Enter key of its own, and a blank
	/// line is not taken for a commit that printed nothing and therefore worked.
	/// </summary>
	/// <param name="line">The line of the plan.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("commit\nsentinel")]
	[InlineData("commit\u0003")]
	public async Task CommitAsync_WhenThePlanOfTheDriverHasABadLine_IsRefusedBeforeAnythingIsSent(string? line)
	{
		// Arrange
		CandidateDevice device = new(_time);
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add(DEVICE_TYPE, () => new LineDriver(line)).Build();
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, TestSessions.Options(DEVICE_TYPE, _time, driverRegistry: registry));
		int sentByTheLogin = device.Transport.Writes.Count;

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		Assert.Equal("Line", Assert.IsAssignableFrom<ArgumentException>(failure).ParamName);
		Assert.Equal([], device.Transport.Writes.Skip(sentByTheLogin));
		Assert.Empty(device.Commits);
		Assert.True(session.IsShellStateKnown);
	}

	// A driver that gives its plan neither a success pattern nor an empty reply that is a success.
	private sealed class NoSuccessDriver(CommitVariant variant, bool usesPlanOf) : DeviceDriver(VyosShell.Descriptor with { Name = DEVICE_TYPE, Aliases = [] })
	{
		protected internal override ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken)
		{
			TimeSpan timeout = TimeSpan.FromSeconds(30);
			CommitPlan plan = usesPlanOf
				? PlanOf(VyosShell.Descriptor.Commit, "commit", variant, timeout, [], emptyReplyIsSuccess: false, [])
				: new CommitPlan { Line = "commit", Variant = variant, Timeout = timeout };
			return CommitPlanAsync(context, plan, cancellationToken);
		}
	}

	// A driver that builds its plan from a line as it is; an empty reply is a success, as it is on many platforms.
	private sealed class LineDriver(string? line) : DeviceDriver(CandidateDescriptors.Base() with { Name = DEVICE_TYPE })
	{
		protected internal override ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken) =>
			CommitPlanAsync(context, new CommitPlan { Line = line!, Timeout = TimeSpan.FromSeconds(30), EmptyReplyIsSuccess = true }, cancellationToken);
	}

	private sealed class CandidatePlanDriver(CommitPlan plan) : DeviceDriver(CandidateDescriptors.Base() with { Name = DEVICE_TYPE })
	{
		protected internal override ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken) =>
			CommitPlanAsync(context, plan, cancellationToken);
	}

	private sealed class MarkerDriver(string value) : DeviceDriver(VyosShell.Descriptor with { Name = DEVICE_TYPE, Aliases = [] })
	{
		protected internal override ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken)
		{
			(IReadOnlyList<string> patterns, IReadOnlyList<CommitQuestion> questions) = MarkersOf(value);
			return CommitPlanAsync(context, new CommitPlan { Line = "commit", Timeout = TimeSpan.FromSeconds(30), SuccessPatterns = patterns, Questions = questions }, cancellationToken);
		}
	}

	// The driver of the mistake: it passes the wait of the request on without ReadBudget, so the zero of the request, which means no limit, reaches the plan.
	private sealed class ZeroWaitDriver(bool usesPlanOf) : DeviceDriver(VyosShell.Descriptor with { Name = DEVICE_TYPE, Aliases = [] })
	{
		internal static CommitPlan BuildPlan(TimeSpan timeout) => BuildPlan(timeout, [], []);

		internal static CommitPlan BuildPlanOfLine(string line) => PlanOf(VyosShell.Descriptor.Commit, line, CommitVariant.Plain, TimeSpan.FromSeconds(30), [], emptyReplyIsSuccess: true, []);

		internal static CommitPlan BuildPlan(TimeSpan timeout, IReadOnlyList<string> successPatterns, IReadOnlyList<CommitQuestion> questions) =>
			PlanOf(VyosShell.Descriptor.Commit, "commit", CommitVariant.Plain, timeout, successPatterns, emptyReplyIsSuccess: true, questions);

		protected internal override ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken)
		{
			TimeSpan timeout = request.Timeout ?? Descriptor.Timing.CommitTimeout;
			CommitPlan plan = usesPlanOf ? BuildPlan(timeout) : new CommitPlan { Line = "commit", Timeout = timeout };
			return CommitPlanAsync(context, plan, cancellationToken);
		}
	}

	private sealed class OwnPlanDriver(CommitPlan plan) : DeviceDriver(VyosShell.Descriptor with { Name = DEVICE_TYPE, Aliases = [] })
	{
		protected internal override ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken) =>
			CommitPlanAsync(context, plan, cancellationToken);
	}
}
