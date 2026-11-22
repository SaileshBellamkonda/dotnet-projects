// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="FleetInputValidation"/>: every rule that fails a workflow before anything is scheduled.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FleetInputValidationTests
{
	private static DeviceTargetV2 Target(string name, string host = "10.0.0.1") => new(name, host);

	#region ValidateTargets

	/// <summary>
	/// Verifies that a valid list, up to the cap, is accepted.
	/// </summary>
	[Theory]
	[InlineData(1)]
	[InlineData(10)]
	[InlineData(NetTillerWorkflowConstants.MAX_FLEET_TARGETS)]
	public void ValidateTargets_WithinTheCap_IsValid(int count)
	{
		// Arrange
		DeviceTargetV2[] targets = [.. Enumerable.Range(1, count).Select(static index => Target("r" + index.ToString(CultureInfo.InvariantCulture)))];

		// Act & Assert
		Assert.Null(FleetInputValidation.ValidateTargets(targets));
	}

	/// <summary>
	/// Verifies that an absent or empty list, a list above the cap, a blank name or host, and a repeated name (ignoring case) are each rejected with a specific message.
	/// </summary>
	[Fact]
	public void ValidateTargets_BrokenLists_AreRejected()
	{
		// Arrange
		DeviceTargetV2[] tooMany = [.. Enumerable.Range(0, NetTillerWorkflowConstants.MAX_FLEET_TARGETS + 1).Select(static index => Target("r" + index.ToString(CultureInfo.InvariantCulture)))];

		// Act & Assert
		Assert.Equal("At least one target is required.", FleetInputValidation.ValidateTargets(null));
		Assert.Equal("At least one target is required.", FleetInputValidation.ValidateTargets([]));
		Assert.Equal("A fleet run accepts at most 500 targets but 501 were supplied.", FleetInputValidation.ValidateTargets(tooMany));
		Assert.Equal("Target #1: The target name is required.", FleetInputValidation.ValidateTargets([Target("a"), Target(" ")]));
		Assert.Equal("Target #0: The target host is required.", FleetInputValidation.ValidateTargets([Target("a", "")]));
		Assert.Equal("Target #2 repeats the name of an earlier target; names must be unique.", FleetInputValidation.ValidateTargets([Target("a"), Target("b"), Target("A")]));
	}

	/// <summary>
	/// Verifies that the messages never echo a host name, because hosts can be sensitive inventory data.
	/// </summary>
	[Fact]
	public void ValidateTargets_Messages_DoNotEchoHosts()
	{
		// Act
		string? message = FleetInputValidation.ValidateTargets([Target("a", "secret-host.example"), Target("a", "secret-host.example")]);

		// Assert
		Assert.DoesNotContain("secret-host", message, StringComparison.Ordinal);
	}

	#endregion

	#region ValidateTarget

	/// <summary>
	/// Verifies the single-target rules.
	/// </summary>
	[Fact]
	public void ValidateTarget_Rules()
	{
		// Act & Assert
		Assert.Equal("The target is required.", FleetInputValidation.ValidateTarget(null));
		Assert.Equal("The target name is required.", FleetInputValidation.ValidateTarget(Target("")));
		Assert.Equal("The target host is required.", FleetInputValidation.ValidateTarget(Target("a", " ")));
		Assert.Null(FleetInputValidation.ValidateTarget(Target("a")));
	}

	#endregion

	#region ValidateCommands

	/// <summary>
	/// Verifies the command-list rules: a list is required unless empty is allowed, and no line may be blank.
	/// </summary>
	[Fact]
	public void ValidateCommands_Rules()
	{
		// Act & Assert
		Assert.Equal("At least one line is required in the list.", FleetInputValidation.ValidateCommands(null, "the list"));
		Assert.Equal("At least one line is required in the list.", FleetInputValidation.ValidateCommands([], "the list"));
		Assert.Null(FleetInputValidation.ValidateCommands([], "the list", allowEmpty: true));
		Assert.Equal("Line #1 of the list is blank.", FleetInputValidation.ValidateCommands(["show version", "  "], "the list"));
		Assert.Null(FleetInputValidation.ValidateCommands(["show version"], "the list"));
	}

	#endregion

	#region ValidateFleetShape

	/// <summary>
	/// Verifies each numeric rule of a fleet run, in the order the messages are checked.
	/// </summary>
	[Theory]
	[InlineData(0, 0, 0, 1, 0, "The wave size (maximum parallelism) must be at least 1.")]
	[InlineData(1, -1, 0, 1, 0, "The canary count must not be negative.")]
	[InlineData(1, 0, -1, 1, 0, "The maximum failure percentage must be between 0 and 100.")]
	[InlineData(1, 0, 101, 1, 0, "The maximum failure percentage must be between 0 and 100.")]
	[InlineData(1, 0, 0, 0, 0, "The continue-as-new interval must be at least 1 device.")]
	[InlineData(1, 0, 0, 1, -1, "The pause between waves must not be negative.")]
	[InlineData(1, 0, 0, 1, 0, null)]
	[InlineData(500, 500, 100, 500, 3600, null)]
	[InlineData(1, 0, 0, 1, 31_622_400, null)]
	[InlineData(1, 0, 0, 1, 31_622_401, "The pause between waves must not exceed 366 days.")]
	public void ValidateFleetShape_Table(int waveSize, int canaryCount, int maxFailurePercent, int continueAsNewEvery, int pauseSeconds, string? expected)
	{
		// Act & Assert
		Assert.Equal(expected, FleetInputValidation.ValidateFleetShape(waveSize, canaryCount, maxFailurePercent, continueAsNewEvery, TimeSpan.FromSeconds(pauseSeconds)));
	}

	#endregion

	#region ValidatePreviousHashes

	/// <summary>
	/// Verifies that absent, empty, single, and distinct hashes are valid, including the same name in a different case as the only entry.
	/// </summary>
	[Fact]
	public void ValidatePreviousHashes_DistinctNames_AreValid()
	{
		// Act & Assert
		Assert.Null(FleetInputValidation.ValidatePreviousHashes(null));
		Assert.Null(FleetInputValidation.ValidatePreviousHashes(new Dictionary<string, string>()));
		Assert.Null(FleetInputValidation.ValidatePreviousHashes(new Dictionary<string, string> { ["R1"] = "AA" }));
		Assert.Null(FleetInputValidation.ValidatePreviousHashes(new Dictionary<string, string> { ["r1"] = "AA", ["r2"] = "BB", ["R10"] = "CC" }));
	}

	/// <summary>
	/// Verifies that two names that differ only by case are rejected (the workflows compare names ignoring case, so they cannot be told apart), and that the
	/// message never contains a device name.
	/// </summary>
	[Fact]
	public void ValidatePreviousHashes_NamesDifferingOnlyByCase_AreRejectedWithoutTheName()
	{
		// Act
		string? message = FleetInputValidation.ValidatePreviousHashes(new Dictionary<string, string> { ["edge-Router"] = "AA", ["other"] = "BB", ["EDGE-router"] = "CC" });

		// Assert
		Assert.Equal("The previous hashes hold two device names that differ only by case; device names are compared case-insensitively, so each device may appear once.", message);
		Assert.DoesNotContain("edge", message, StringComparison.OrdinalIgnoreCase);
	}

	#endregion

	#region ValidateRetry

	/// <summary>
	/// Verifies the retry-policy rules, and that no policy means the default.
	/// </summary>
	[Fact]
	public void ValidateRetry_Rules()
	{
		// Act & Assert
		Assert.Null(FleetInputValidation.ValidateRetry(null));
		Assert.Null(FleetInputValidation.ValidateRetry(new DeviceRetryPolicyV2()));
		Assert.Equal("The retry policy needs at least one attempt.", FleetInputValidation.ValidateRetry(new DeviceRetryPolicyV2 { MaxAttempts = 0 }));
		Assert.Equal("The retry intervals must be positive.", FleetInputValidation.ValidateRetry(new DeviceRetryPolicyV2 { FirstInterval = TimeSpan.Zero }));
		Assert.Equal("The retry intervals must be positive.", FleetInputValidation.ValidateRetry(new DeviceRetryPolicyV2 { MaxInterval = TimeSpan.FromSeconds(-1) }));
		Assert.Equal("The retry backoff coefficient must be a finite number of at least 1.", FleetInputValidation.ValidateRetry(new DeviceRetryPolicyV2 { BackoffCoefficient = 0.5 }));
		Assert.Equal("The retry backoff coefficient must be a finite number of at least 1.", FleetInputValidation.ValidateRetry(new DeviceRetryPolicyV2 { BackoffCoefficient = double.NaN }));
	}

	/// <summary>
	/// Verifies the upper bound of the retry intervals: the longest is 366 days (a sanity bound, not a limit of the timer), so an interval such as
	/// <see cref="TimeSpan.MaxValue"/> fails the workflow before anything is scheduled instead of overflowing the arithmetic of the retry (the workflow engine sets the timer at
	/// <c>CurrentUtcDateTime + delay</c>).
	/// </summary>
	[Fact]
	public void ValidateRetry_IntervalsAboveTheBound_AreRejected()
	{
		// Arrange
		TimeSpan longest = TimeSpan.FromDays(NetTillerWorkflowConstants.MAX_TIMER_DAYS);

		// Act & Assert
		Assert.Null(FleetInputValidation.ValidateRetry(new DeviceRetryPolicyV2 { FirstInterval = longest, MaxInterval = longest }));
		Assert.Equal("The retry intervals must not exceed 366 days.", FleetInputValidation.ValidateRetry(new DeviceRetryPolicyV2 { FirstInterval = longest + TimeSpan.FromTicks(1) }));
		Assert.Equal("The retry intervals must not exceed 366 days.", FleetInputValidation.ValidateRetry(new DeviceRetryPolicyV2 { MaxInterval = TimeSpan.MaxValue }));
		Assert.Equal("The retry intervals must not exceed 366 days.", FleetInputValidation.ValidateRetry(new DeviceRetryPolicyV2 { FirstInterval = TimeSpan.MaxValue, MaxInterval = TimeSpan.MaxValue }));
	}

	#endregion

	#region ValidateSchedule

	/// <summary>
	/// Verifies the polling-schedule rules.
	/// </summary>
	[Fact]
	public void ValidateSchedule_Rules()
	{
		// Arrange
		TimeSpan one = TimeSpan.FromSeconds(1);

		// Act & Assert
		Assert.Null(FleetInputValidation.ValidateSchedule(one, 1.5, one, TimeSpan.Zero));
		Assert.Equal("The polling intervals must be positive.", FleetInputValidation.ValidateSchedule(TimeSpan.Zero, 1.5, one, one));
		Assert.Equal("The polling intervals must be positive.", FleetInputValidation.ValidateSchedule(one, 1.5, TimeSpan.Zero, one));
		Assert.Equal("The backoff coefficient must be a finite number of at least 1.", FleetInputValidation.ValidateSchedule(one, 0.9, one, one));
		Assert.Equal("The timeout must not be negative.", FleetInputValidation.ValidateSchedule(one, 1.5, one, -one));
	}

	/// <summary>
	/// Verifies the upper bound of a polling schedule (an interval, the longest interval, the timeout): 366 days each, so a value that would make
	/// <c>CurrentUtcDateTime + delay</c> overflow fails the workflow before anything is scheduled.
	/// </summary>
	[Fact]
	public void ValidateSchedule_ValuesAboveTheBound_AreRejected()
	{
		// Arrange
		TimeSpan one = TimeSpan.FromSeconds(1);
		TimeSpan longest = TimeSpan.FromDays(NetTillerWorkflowConstants.MAX_TIMER_DAYS);
		TimeSpan tooLong = longest + TimeSpan.FromTicks(1);

		// Act & Assert
		Assert.Null(FleetInputValidation.ValidateSchedule(longest, 1.5, longest, longest));
		Assert.Equal("The polling intervals must not exceed 366 days.", FleetInputValidation.ValidateSchedule(tooLong, 1.5, one, one));
		Assert.Equal("The polling intervals must not exceed 366 days.", FleetInputValidation.ValidateSchedule(one, 1.5, TimeSpan.MaxValue, one));
		Assert.Equal("The polling intervals must not exceed 366 days.", FleetInputValidation.ValidateSchedule(TimeSpan.MaxValue, 1.5, TimeSpan.MaxValue, TimeSpan.Zero));
		Assert.Equal("The timeout must not exceed 366 days.", FleetInputValidation.ValidateSchedule(one, 1.5, one, tooLong));
		Assert.Equal("The timeout must not exceed 366 days.", FleetInputValidation.ValidateSchedule(one, 1.5, one, TimeSpan.MaxValue));
	}

	#endregion

	#region ValidateSources

	/// <summary>
	/// Verifies that at least one defined configuration source is required.
	/// </summary>
	[Fact]
	public void ValidateSources_Rules()
	{
		// Act & Assert
		Assert.Null(FleetInputValidation.ValidateSources([DeviceConfigSource.Running, DeviceConfigSource.Startup]));
		Assert.Equal("At least one configuration source is required.", FleetInputValidation.ValidateSources([]));
		Assert.Equal("At least one configuration source is required.", FleetInputValidation.ValidateSources(null));
		Assert.Equal("A configuration source is not recognized.", FleetInputValidation.ValidateSources([(DeviceConfigSource)42]));
	}

	#endregion

	#region ValidateChange

	/// <summary>
	/// Verifies that a well-formed change with every option set is accepted.
	/// </summary>
	[Fact]
	public void ValidateChange_FullyPopulated_IsValid()
	{
		// Arrange
		ConfigChangeV2 change = new(["ntp server 10.0.0.1"])
		{
			Guard = new DeviceConfigGuardV2("show running-config", "ntp server", "hostname"),
			RollbackCommands = ["no ntp server 10.0.0.1"],
			Verify = new ConfigVerifyV2(["show ntp"], ["10\\.0\\.0\\.1"]) { ForbidPatterns = ["error"] },
		};

		// Act & Assert
		Assert.Null(FleetInputValidation.ValidateChange(change));
	}

	/// <summary>
	/// Verifies each rule that rejects a change: no change, blank or missing lines, a guard without a command, an invalid guard or verification pattern, and a broken verification schedule.
	/// </summary>
	[Fact]
	public void ValidateChange_BrokenChanges_AreRejected()
	{
		// Act & Assert
		Assert.Equal("The verification expect pattern #1 must not be null (use an empty string to accept any output).", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { Verify = new ConfigVerifyV2(["show"], ["ok", null!]) }));
		Assert.Equal("The change is required.", FleetInputValidation.ValidateChange(null));
		Assert.Equal("At least one line is required in the change commands.", FleetInputValidation.ValidateChange(new ConfigChangeV2([])));
		Assert.Equal("Line #0 of the change commands is blank.", FleetInputValidation.ValidateChange(new ConfigChangeV2([" "])));
		Assert.Equal("Line #1 of the rollback commands is blank.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { RollbackCommands = ["b", ""] }));
		Assert.Equal("The guard command is required.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { Guard = new DeviceConfigGuardV2(" ") }));
		Assert.Equal("The guard pattern #1 is not a valid regular expression.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { Guard = new DeviceConfigGuardV2("show", "ok", "(") }));
		Assert.Equal("At least one line is required in the verification commands.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { Verify = new ConfigVerifyV2([], ["x"]) }));
		Assert.Equal("The verification expect pattern #0 is not a valid regular expression.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { Verify = new ConfigVerifyV2(["show"], ["["]) }));
		Assert.Equal("The verification forbid pattern #0 is not a valid regular expression.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { Verify = new ConfigVerifyV2(["show"], ["ok"]) { ForbidPatterns = ["("] } }));
		Assert.Equal("The polling intervals must be positive.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { Verify = new ConfigVerifyV2(["show"], ["ok"]) { Interval = TimeSpan.Zero } }));
	}

	#endregion

	#region Read timeouts

	/// <summary>
	/// Verifies that a read timeout may be absent, zero (no limit), or positive, and that any negative value (including an infinite timeout) is rejected with a message that names the setting.
	/// </summary>
	[Fact]
	public void ValidateReadTimeout_RejectsOnlyNegativeValues()
	{
		// Act & Assert
		Assert.Null(FleetInputValidation.ValidateReadTimeout(null, "command read timeout"));
		Assert.Null(FleetInputValidation.ValidateReadTimeout(TimeSpan.Zero, "command read timeout"));
		Assert.Null(FleetInputValidation.ValidateReadTimeout(TimeSpan.FromSeconds(30), "command read timeout"));
		Assert.Equal("The command read timeout must not be negative.", FleetInputValidation.ValidateReadTimeout(TimeSpan.FromMilliseconds(-1), "command read timeout"));
		Assert.Equal("The command read timeout must not be negative.", FleetInputValidation.ValidateReadTimeout(Timeout.InfiniteTimeSpan, "command read timeout"));
	}

	/// <summary>
	/// Verifies the upper bound of a read timeout: <see cref="NetTillerWorkflowConstants.MAX_DEVICE_TIMEOUT_MILLISECONDS"/> milliseconds (the bound of the NetTiller options; a longer
	/// wait cannot be timed), so a larger value fails the workflow before any step is scheduled.
	/// </summary>
	[Fact]
	public void ValidateReadTimeout_ValuesAboveTheBound_AreRejected()
	{
		// Arrange
		TimeSpan longest = TimeSpan.FromMilliseconds(NetTillerWorkflowConstants.MAX_DEVICE_TIMEOUT_MILLISECONDS);

		// Act & Assert
		Assert.Null(FleetInputValidation.ValidateReadTimeout(longest, "command read timeout"));
		Assert.Equal("The command read timeout must not exceed 2147483647 milliseconds.", FleetInputValidation.ValidateReadTimeout(longest + TimeSpan.FromMilliseconds(1), "command read timeout"));
		Assert.Equal("The command read timeout must not exceed 2147483647 milliseconds.", FleetInputValidation.ValidateReadTimeout(TimeSpan.MaxValue, "command read timeout"));
	}

	/// <summary>
	/// Verifies the upper bounds a change adds: a commit timeout above the device bound, a reconcile timeout above 366 days (a timer), and a change read timeout above the device bound.
	/// </summary>
	[Fact]
	public void ValidateChange_TimingsAboveTheBounds_AreRejected()
	{
		// Act & Assert
		Assert.Equal("The commit timeout must not exceed 2147483647 milliseconds.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { CommitTimeout = TimeSpan.MaxValue }));
		Assert.Equal("The commit reconcile timeout must not exceed 366 days.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { CommitReconcileTimeout = TimeSpan.MaxValue }));
		Assert.Equal("The change read timeout must not exceed 2147483647 milliseconds.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { ReadTimeout = TimeSpan.MaxValue }));
		Assert.Equal("The polling intervals must not exceed 366 days.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { Verify = new ConfigVerifyV2(["show"], ["ok"]) { MaxInterval = TimeSpan.MaxValue } }));
		Assert.Null(FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { CommitTimeout = TimeSpan.FromMilliseconds(int.MaxValue), CommitReconcileTimeout = TimeSpan.FromDays(366) }));
	}

	/// <summary>
	/// Verifies that a change and its verification are rejected for a negative read timeout, before any step runs.
	/// </summary>
	[Fact]
	public void ValidateChange_NegativeReadTimeouts_AreRejected()
	{
		// Act & Assert
		Assert.Equal("The change read timeout must not be negative.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { ReadTimeout = TimeSpan.FromSeconds(-1) }));
		Assert.Equal("The verification read timeout must not be negative.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { Verify = new ConfigVerifyV2(["show"], ["ok"]) { ReadTimeout = TimeSpan.FromSeconds(-1) } }));
		Assert.Null(FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { ReadTimeout = TimeSpan.Zero, Verify = new ConfigVerifyV2(["show"], ["ok"]) { ReadTimeout = TimeSpan.FromSeconds(5) } }));
	}

	#endregion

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
