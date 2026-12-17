// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class CommitPlanTests
{
	// The success patterns and the questions of one case: the cases up to answer-control cannot be used by the engine, the rest sit on the other side of the bounds.
	private static (IReadOnlyList<string> Patterns, IReadOnlyList<CommitQuestion> Questions) MarkersOf(string value)
	{
		CommitQuestion usable = new() { Pattern = "proceed", Answer = "y" };
		return value switch
		{
			"patterns-null" => (null!, []),
			"pattern-null" => (["done", null!], []),
			"pattern-invalid" => (["done", "sentinel("], []),
			"questions-null" => ([], null!),
			"question-null" => ([], [usable, null!]),
			"question-pattern-null" => ([], [usable with { Pattern = null! }]),
			"question-pattern-empty" => ([], [usable with { Pattern = string.Empty }]),
			"question-pattern-invalid" => ([], [usable, usable with { Pattern = "sentinel(" }]),
			"question-pattern-matches-empty" => ([], [usable with { Pattern = "x*" }]),
			"question-pattern-options" => ([], [usable with { Pattern = @"(sentinel)\1", Options = RegexOptions.NonBacktracking }]),
			"answer-null" => ([], [usable with { Answer = null! }]),
			"answer-two-lines" => ([], [usable with { Answer = "y\nsentinel" }]),
			"answer-control" => ([], [usable with { Answer = "sentinel\u0007" }]),
			"pattern-empty" => ([string.Empty], []),
			"pattern-matches-empty" => (["x*"], []),
			"question-options" => ([], [usable with { Pattern = "PROCEED", Options = RegexOptions.IgnoreCase }]),
			"answer-empty" => ([], [usable with { Answer = string.Empty }]),
			"answer-trailing-break" => ([], [usable with { Answer = "y\n" }]),
			"answer-tab" => ([], [usable with { Answer = "y\tn" }]),
			_ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown case."),
		};
	}

	/// <summary>
	/// Verifies that success patterns and questions that the engine could not use are refused where they are assigned, by an object initializer, by a copy of a plan and by <c>PlanOf</c>, with a message that quotes neither a pattern nor an answer,
	/// and that the values on the other side of each bound are accepted: an empty success pattern and one that matches the empty string, which the judge of the reply can use, and an answer that is empty, ends in a line break or holds a tab,
	/// which the write of a line can send.
	/// </summary>
	/// <param name="value">The case of <c>MarkersOf</c>.</param>
	/// <param name="member">The member that the refusal names, or <see langword="null"/> for a value that is accepted.</param>
	[Theory]
	[InlineData("patterns-null", "SuccessPatterns")]
	[InlineData("pattern-null", "SuccessPatterns")]
	[InlineData("pattern-invalid", "SuccessPatterns")]
	[InlineData("questions-null", "Questions")]
	[InlineData("question-null", "Questions")]
	[InlineData("question-pattern-null", "Questions")]
	[InlineData("question-pattern-empty", "Questions")]
	[InlineData("question-pattern-invalid", "Questions")]
	[InlineData("question-pattern-matches-empty", "Questions")]
	[InlineData("question-pattern-options", "Questions")]
	[InlineData("answer-null", "Questions")]
	[InlineData("answer-two-lines", "Questions")]
	[InlineData("answer-control", "Questions")]
	[InlineData("pattern-empty", null)]
	[InlineData("pattern-matches-empty", null)]
	[InlineData("question-options", null)]
	[InlineData("answer-empty", null)]
	[InlineData("answer-trailing-break", null)]
	[InlineData("answer-tab", null)]
	public void Markers_ThatTheEngineCouldNotUse_AreRefusedWhereTheyAreAssigned(string value, string? member)
	{
		// Arrange
		(IReadOnlyList<string> patterns, IReadOnlyList<CommitQuestion> questions) = MarkersOf(value);
		CommitPlan valid = new() { Line = "commit", Timeout = TimeSpan.FromSeconds(30) };

		// Act
		Exception?[] failures =
		[
			Record.Exception(() => _ = new CommitPlan { Line = "commit", Timeout = TimeSpan.FromSeconds(30), SuccessPatterns = patterns, Questions = questions }),
			Record.Exception(() => _ = valid with { SuccessPatterns = patterns, Questions = questions }),
			Record.Exception(() => _ = ZeroWaitDriver.BuildPlan(TimeSpan.FromSeconds(30), patterns, questions)),
		];

		// Assert
		Assert.All(
			failures,
			failure =>
			{
				if (member is null)
				{
					Assert.Null(failure);
					return;
				}

				ArgumentException refusal = Assert.IsAssignableFrom<ArgumentException>(failure);
				Assert.Equal(patterns is null || questions is null ? typeof(ArgumentNullException) : typeof(ArgumentException), refusal.GetType());

				// PlanOf refuses a list that is null under the name of its parameter, which differs from the name of the member in its first letter only.
				Assert.Equal(member, refusal.ParamName, ignoreCase: true);
				Assert.DoesNotContain("sentinel", refusal.Message, StringComparison.Ordinal);
			});
	}

	/// <summary>
	/// Verifies that a driver whose plan holds success patterns or questions that the engine could not use is refused before anything is sent: the device receives no line, neither the one that enters the configuration mode nor the commit.
	/// </summary>
	/// <param name="value">The case of <c>MarkersOf</c>.</param>
	/// <param name="member">The member that the refusal names.</param>
	[Theory]
	[InlineData("patterns-null", "SuccessPatterns")]
	[InlineData("pattern-null", "SuccessPatterns")]
	[InlineData("pattern-invalid", "SuccessPatterns")]
	[InlineData("questions-null", "Questions")]
	[InlineData("question-null", "Questions")]
	[InlineData("question-pattern-null", "Questions")]
	[InlineData("question-pattern-empty", "Questions")]
	[InlineData("question-pattern-invalid", "Questions")]
	[InlineData("question-pattern-matches-empty", "Questions")]
	[InlineData("question-pattern-options", "Questions")]
	[InlineData("answer-null", "Questions")]
	[InlineData("answer-two-lines", "Questions")]
	[InlineData("answer-control", "Questions")]
	public async Task CommitAsync_WhenThePlanOfTheDriverHasAnUnusableMarkerOrQuestion_IsRefusedBeforeAnythingIsSent(string value, string member)
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add(DEVICE_TYPE, () => new MarkerDriver(value)).Build();
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options(DEVICE_TYPE, _time, driverRegistry: registry));
		int sentByTheLogin = transport.Writes.Count;

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		Assert.Equal([], transport.Writes.Skip(sentByTheLogin));
		Assert.Empty(device.Commits);
		Assert.Equal(member, Assert.IsAssignableFrom<ArgumentException>(failure).ParamName);
	}

	/// <summary>
	/// Verifies that a plan that cannot report success, with no success pattern and no empty reply that is one, is refused before anything is sent, whatever its form: the device receives no line, neither the one that enters the configuration
	/// mode nor the commit, and the session stays usable.
	/// </summary>
	/// <param name="variant">The form of the commit.</param>
	/// <param name="usesPlanOf">Whether the driver builds its plan with <c>PlanOf</c> rather than with an object initializer.</param>
	[Theory]
	[InlineData(CommitVariant.Plain, false)]
	[InlineData(CommitVariant.Plain, true)]
	[InlineData(CommitVariant.Confirmed, false)]
	[InlineData(CommitVariant.Check, false)]
	public async Task CommitAsync_WhenThePlanOfTheDriverCannotReportSuccess_IsRefusedBeforeAnythingIsSent(CommitVariant variant, bool usesPlanOf)
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add(DEVICE_TYPE, () => new NoSuccessDriver(variant, usesPlanOf)).Build();
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options(DEVICE_TYPE, _time, driverRegistry: registry));
		int sentByTheLogin = transport.Writes.Count;

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		Assert.Equal([], transport.Writes.Skip(sentByTheLogin));
		Assert.Empty(device.Commits);
		ArgumentException refusal = Assert.IsType<ArgumentException>(failure);
		Assert.Equal("plan", refusal.ParamName);
		Assert.StartsWith("The commit plan cannot report success: it has no success pattern and an empty reply is not a success.", refusal.Message, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that one way to report success is enough for a plan: a success pattern while an empty reply is none, and an empty reply as the success of a plan that has no pattern.
	/// </summary>
	/// <param name="reply">What the device prints for the commit.</param>
	/// <param name="emptyReplyIsSuccess">Whether the plan takes an empty reply for a success; it then has no pattern, and otherwise it has one.</param>
	[Theory]
	[InlineData("commit complete", false)]
	[InlineData("", true)]
	public async Task CommitAsync_WhenThePlanOfTheDriverHasOneWayToReportSuccess_Commits(string reply, bool emptyReplyIsSuccess)
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitReply = reply };
		IReadOnlyList<string> patterns = emptyReplyIsSuccess ? [] : ["commit complete"];
		CommitPlan plan = new() { Line = "commit", Timeout = TimeSpan.FromSeconds(30), SuccessPatterns = patterns, EmptyReplyIsSuccess = emptyReplyIsSuccess };
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add(DEVICE_TYPE, () => new CandidatePlanDriver(plan)).Build();
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, TestSessions.Options(DEVICE_TYPE, _time, driverRegistry: registry));

		// Act
		_ = await session.CommitAsync(cancellationToken: Token);

		// Assert
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies what a refused plan leaves behind when the commit is part of a send: the lines are sent before the commit step, so they stay in the candidate, and no commit line is written.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenThePlanOfTheCommitCannotReportSuccess_SendsTheLinesAndNoCommitLine()
	{
		// Arrange
		CandidateDevice device = new(_time);
		CommitPlan plan = new() { Line = "commit", Timeout = TimeSpan.FromSeconds(30) };
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add(DEVICE_TYPE, () => new CandidatePlanDriver(plan)).Build();
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, TestSessions.Options(DEVICE_TYPE, _time, driverRegistry: registry));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true }, Token));

		// Assert
		Assert.Equal("plan", Assert.IsType<ArgumentException>(failure).ParamName);
		Assert.Equal(["set a"], device.Candidate);
		Assert.Empty(device.Commits);
		Assert.True(device.InConfig);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the plan of every form of commit request that a built-in driver offers can report success, so none of them meets the refusal: for each device type that commits, the plan of each form its description declares goes through
	/// the check of the engine. The expected device types and forms are written out, so that a driver, a form or an alias that stops being planned is seen. The commit forms that a driver package builds from its own options are not built here.
	/// </summary>
	[Fact]
	public void PlansOfEveryBuiltInDriverThatCommits_CanReportSuccess()
	{
		// Arrange
		SortedSet<string> checkedPlans = new(StringComparer.Ordinal);

		// Act
		foreach (string deviceType in AllDrivers.Registry.DeviceTypes)
		{
			DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
			if (!driver.SupportsCommit)
			{
				continue;
			}

			foreach ((string form, CommitRequest request) in FormsOf(driver.Platform.Commit.Features))
			{
				DescriptorFlows.ThrowIfSuccessCannotBeReported(DescriptorFlows.PlanCommit(driver.Platform, request));
				_ = checkedPlans.Add($"{deviceType}:{form}");
			}
		}

		// Assert
		Assert.Equal(
			[
				"brocade_vyos:comment", "brocade_vyos:plain",
				"cisco_xr:comment", "cisco_xr:confirmed", "cisco_xr:plain",
				"huawei_vrpv8:comment", "huawei_vrpv8:plain",
				"juniper:check", "juniper:comment", "juniper:confirmed", "juniper:plain",
				"juniper_junos:check", "juniper_junos:comment", "juniper_junos:confirmed", "juniper_junos:plain",
				"nokia_srl:plain",
				"paloalto_panos:comment", "paloalto_panos:plain",
				"vyatta_vyos:comment", "vyatta_vyos:plain",
				"vyos:comment", "vyos:plain",
			],
			checkedPlans);
	}

	private static IEnumerable<(string Form, CommitRequest Request)> FormsOf(CommitFeatures features)
	{
		yield return ("plain", new CommitRequest());

		if (features.HasFlag(CommitFeatures.Comment))
		{
			yield return ("comment", new CommitRequest { Comment = "note" });
		}

		if (features.HasFlag(CommitFeatures.Confirmed))
		{
			yield return ("confirmed", new CommitRequest { ConfirmDelay = TimeSpan.FromMinutes(10) });
		}

		if (features.HasFlag(CommitFeatures.Check))
		{
			yield return ("check", new CommitRequest { Check = true });
		}
	}
}
