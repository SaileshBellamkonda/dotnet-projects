// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

public sealed partial class FleetInputValidationTests
{
	#region Collecting every problem

	/// <summary>
	/// Verifies that the first-problem form of every check is the first entry of the collecting form, so that the messages a caller has always seen stay the first thing it reads.
	/// </summary>
	[Fact]
	public void Validate_IsTheFirstEntryOfCollect()
	{
		// Arrange
		ConfigChangeV2 change = new(["", "ntp"]) { RollbackCommands = [" "], CommitTimeout = TimeSpan.FromSeconds(-1) };
		ValidationProblems problems = new();

		// Act
		FleetInputValidation.CollectChange(change, problems);

		// Assert
		Assert.Equal(problems.Messages[0], FleetInputValidation.ValidateChange(change));
		Assert.Equal(["Line #0 of the change commands is blank.", "Line #0 of the rollback commands is blank.", "The commit timeout must not be negative."], problems.Messages);
	}

	/// <summary>
	/// Verifies that a change with several faults reports each of them in one pass, in the order the checks run: the lines, the rollback lines, the save mode, the timeouts, the guard, and the verification.
	/// </summary>
	[Fact]
	public void CollectChange_SeveralFaults_ReportsEveryOne()
	{
		// Arrange
		ConfigChangeV2 change = new([])
		{
			SaveMode = (ConfigPushSaveMode)42,
			CommitReconcileTimeout = TimeSpan.FromSeconds(-1),
			ReadTimeout = TimeSpan.FromSeconds(-1),
			Guard = new DeviceConfigGuardV2(" ", "(", null),
			Verify = new ConfigVerifyV2([], ["["]) { ForbidPatterns = ["("], Interval = TimeSpan.Zero, Timeout = TimeSpan.FromSeconds(-1) },
		};
		ValidationProblems problems = new();

		// Act
		FleetInputValidation.CollectChange(change, problems);

		// Assert
		Assert.Equal(
			[
				"At least one line is required in the change commands.",
				"The save mode is not recognized.",
				"The commit reconcile timeout must not be negative.",
				"The change read timeout must not be negative.",
				"The guard command is required.",
				"The guard pattern #0 is not a valid regular expression.",
				"At least one line is required in the verification commands.",
				"The verification expect pattern #0 is not a valid regular expression.",
				"The verification forbid pattern #0 is not a valid regular expression.",
				"The polling intervals must be positive.",
				"The timeout must not be negative.",
			],
			problems.Messages);
	}

	/// <summary>
	/// Verifies that the problems of several targets are all reported with the index of their target, and that a repeated name is reported only for a target that is otherwise valid.
	/// </summary>
	[Fact]
	public void CollectTargets_SeveralBrokenTargets_ReportsEachWithItsIndex()
	{
		// Arrange
		ValidationProblems problems = new();

		// Act
		FleetInputValidation.CollectTargets([Target(" ", ""), Target("b"), Target("B"), null!, Target("c", " ")], problems);

		// Assert
		Assert.Equal(
			[
				"Target #0: The target name is required.",
				"Target #0: The target host is required.",
				"Target #2 repeats the name of an earlier target; names must be unique.",
				"Target #3: The target is required.",
				"Target #4: The target host is required.",
			],
			problems.Messages);
	}

	/// <summary>
	/// Verifies that the other collecting checks report every problem they find: blank lines, the bounds of a retry policy and of a fleet shape, and the sources.
	/// </summary>
	[Fact]
	public void Collect_SeveralFaultsOfOneKind_ReportsEveryOne()
	{
		// Arrange
		ValidationProblems problems = new();

		// Act
		FleetInputValidation.CollectCommands(["a", " ", "", "b"], "the list", allowEmpty: false, problems);
		FleetInputValidation.CollectRetry(new DeviceRetryPolicyV2 { MaxAttempts = 0, FirstInterval = TimeSpan.Zero, BackoffCoefficient = double.NaN }, problems);
		FleetInputValidation.CollectFleetShape(0, -1, 101, 0, TimeSpan.MaxValue, problems);

		// Assert
		Assert.Equal(
			[
				"Line #1 of the list is blank.",
				"Line #2 of the list is blank.",
				"The retry policy needs at least one attempt.",
				"The retry intervals must be positive.",
				"The retry backoff coefficient must be a finite number of at least 1.",
				"The wave size (maximum parallelism) must be at least 1.",
				"The canary count must not be negative.",
				"The maximum failure percentage must be between 0 and 100.",
				"The continue-as-new interval must be at least 1 device.",
				"The pause between waves must not exceed 366 days.",
			],
			problems.Messages);
	}

	/// <summary>
	/// Verifies that a collector keeps at most <see cref="NetTillerWorkflowConstants.MAX_VALIDATION_MESSAGES"/> problems but still counts the ones it drops, so a check that compares the count before
	/// and after (the repeated-name check) keeps working on a badly broken list.
	/// </summary>
	[Fact]
	public void CollectCommands_MoreProblemsThanTheBound_KeepsTheBoundAndCountsAll()
	{
		// Arrange
		ValidationProblems problems = new();
		string[] blank = [.. Enumerable.Repeat(" ", NetTillerWorkflowConstants.MAX_VALIDATION_MESSAGES + 10)];

		// Act
		FleetInputValidation.CollectCommands(blank, "the list", allowEmpty: false, problems);

		// Assert
		Assert.Equal(NetTillerWorkflowConstants.MAX_VALIDATION_MESSAGES, problems.Messages.Count);
		Assert.Equal(blank.Length, problems.Reported);
		Assert.Equal("Line #0 of the list is blank.", problems.Messages[0]);
	}

	/// <summary>
	/// Verifies that a problem added with a prefix is recorded behind that prefix, and that a check that found no problem (a <see langword="null"/> message) records nothing, not even the prefix.
	/// </summary>
	[Fact]
	public void Add_WithAPrefix_RecordsThePrefixedMessageAndIgnoresNull()
	{
		// Arrange
		ValidationProblems problems = new();

		// Act
		problems.Add("Target #2: ", "The target host is required.");
		problems.Add("Target #3: ", null);

		// Assert
		Assert.Equal(["Target #2: The target host is required."], problems.Messages);
		Assert.Equal(1, problems.Reported);
	}

	/// <summary>
	/// Verifies that a verification whose expected pattern list is missing (as opposed to empty, which accepts any output) is rejected.
	/// </summary>
	[Fact]
	public void ValidateChange_VerifyWithoutAnExpectPatternList_IsRejectedButAnEmptyListIsAccepted()
	{
		// Act & Assert
		Assert.Equal("The verification's expected pattern list is required (it may be empty).", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { Verify = new ConfigVerifyV2(["show"], null!) }));
		Assert.Null(FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { Verify = new ConfigVerifyV2(["show"], []) }));
	}

	#endregion
}
