// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Unit tests for <see cref="OrchestrationInputValidation"/>: for each of the nine orchestrations, a valid input has no problem and a broken one reports every problem in one pass, so that a
/// caller fixes the input once.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OrchestrationInputValidationTests
{
	private static readonly DeviceTargetV2 _target = new("r1", "10.0.0.1");
	private static readonly DeviceTargetV2 _nameless = new(" ", "");
	private static readonly DeviceTargetV2[] _targets = [new("r1", "10.0.0.1"), new("r2", "10.0.0.2")];
	private static readonly CommandRunSpecV2 _spec = new(["show version"]);
	private static readonly ConfigChangeV2 _change = new(["ntp server 10.0.0.1"]);
	private static readonly DeviceRetryPolicyV2 _badRetry = new() { MaxAttempts = 0, BackoffCoefficient = 0.5 };

	#region Valid inputs

	/// <summary>
	/// Verifies that an input with every member at its default and the required members set has no problem, for each orchestration.
	/// </summary>
	[Fact]
	public void ValidInputs_HaveNoProblem()
	{
		// Act & Assert
		Assert.Empty(OrchestrationInputValidation.ValidateWait(new DeviceWaitInputV2(_target)));
		Assert.Empty(OrchestrationInputValidation.ValidateRun(new DeviceRunInputV2(_target, _spec)));
		Assert.Empty(OrchestrationInputValidation.ValidateFleetRun(new FleetRunInputV2(_targets, _spec)));
		Assert.Empty(OrchestrationInputValidation.ValidateBackup(new ConfigBackupInputV2(_target)));
		Assert.Empty(OrchestrationInputValidation.ValidateFleetBackup(new FleetBackupInputV2(_targets)));
		Assert.Empty(OrchestrationInputValidation.ValidateScheduledBackup(new FleetScheduledBackupInputV2(_targets)));
		Assert.Empty(OrchestrationInputValidation.ValidateConfigPush(new ConfigPushInputV2(_target, _change)));
		Assert.Empty(OrchestrationInputValidation.ValidateFleetPush(new FleetPushInputV2(_targets, _change)));
		Assert.Empty(OrchestrationInputValidation.ValidatePortDown(new PortDownInputV2(_target, ["Gi0/1"])));
	}

	/// <summary>
	/// Verifies that a missing input is a programming error for every validator.
	/// </summary>
	[Fact]
	public void NullInput_Throws()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => OrchestrationInputValidation.ValidateWait(null!));
		Assert.Throws<ArgumentNullException>(() => OrchestrationInputValidation.ValidateRun(null!));
		Assert.Throws<ArgumentNullException>(() => OrchestrationInputValidation.ValidateFleetRun(null!));
		Assert.Throws<ArgumentNullException>(() => OrchestrationInputValidation.ValidateBackup(null!));
		Assert.Throws<ArgumentNullException>(() => OrchestrationInputValidation.ValidateFleetBackup(null!));
		Assert.Throws<ArgumentNullException>(() => OrchestrationInputValidation.ValidateScheduledBackup(null!));
		Assert.Throws<ArgumentNullException>(() => OrchestrationInputValidation.ValidateConfigPush(null!));
		Assert.Throws<ArgumentNullException>(() => OrchestrationInputValidation.ValidateFleetPush(null!));
		Assert.Throws<ArgumentNullException>(() => OrchestrationInputValidation.ValidatePortDown(null!));
	}

	#endregion

	#region Every problem at once

	/// <summary>
	/// Verifies that the wait input reports the target and every fault of its schedule together.
	/// </summary>
	[Fact]
	public void ValidateWait_SeveralFaults_ReportsEveryOne()
	{
		// Arrange
		DeviceWaitInputV2 input = new(_nameless) { Interval = TimeSpan.Zero, BackoffCoefficient = 0.5, Timeout = TimeSpan.FromSeconds(-1) };

		// Act & Assert
		Assert.Equal(
			[
				"The target name is required.",
				"The target host is required.",
				"The polling intervals must be positive.",
				"The backoff coefficient must be a finite number of at least 1.",
				"The timeout must not be negative.",
			],
			OrchestrationInputValidation.ValidateWait(input));
	}

	/// <summary>
	/// Verifies that the run input reports a missing command specification as one problem and does not look inside it, and that a specification with faults reports each of them.
	/// </summary>
	[Fact]
	public void ValidateRun_MissingSpecification_IsOneProblem_AndAFaultySpecificationReportsEveryFault()
	{
		// Act
		IReadOnlyList<string> missing = OrchestrationInputValidation.ValidateRun(new DeviceRunInputV2(_target, null!) { Retry = _badRetry });
		IReadOnlyList<string> faulty = OrchestrationInputValidation.ValidateRun(new DeviceRunInputV2(_target, new CommandRunSpecV2(["show", " "]) { ReadTimeout = TimeSpan.FromSeconds(-1) }));

		// Assert
		Assert.Equal(["The command specification is required.", "The retry policy needs at least one attempt.", "The retry backoff coefficient must be a finite number of at least 1."], missing);
		Assert.Equal(["Line #1 of the command list is blank.", "The command read timeout must not be negative."], faulty);
	}

	/// <summary>
	/// Verifies that the fleet run input reports the targets, the specification, the shape and the retry policy together.
	/// </summary>
	[Fact]
	public void ValidateFleetRun_SeveralFaults_ReportsEveryOne()
	{
		// Arrange
		FleetRunInputV2 input = new([], new CommandRunSpecV2([])) { MaxParallel = 0, MaxFailurePercent = 101, Retry = _badRetry };

		// Act & Assert
		Assert.Equal(
			[
				"At least one target is required.",
				"At least one line is required in the command list.",
				"The wave size (maximum parallelism) must be at least 1.",
				"The maximum failure percentage must be between 0 and 100.",
				"The retry policy needs at least one attempt.",
				"The retry backoff coefficient must be a finite number of at least 1.",
			],
			OrchestrationInputValidation.ValidateFleetRun(input));
	}

	/// <summary>
	/// Verifies that the backup input reports the target, the sources and the retry policy together.
	/// </summary>
	[Fact]
	public void ValidateBackup_SeveralFaults_ReportsEveryOne()
	{
		// Arrange
		ConfigBackupInputV2 input = new(_nameless) { Sources = [], Retry = new DeviceRetryPolicyV2 { MaxInterval = TimeSpan.Zero } };

		// Act & Assert
		Assert.Equal(
			[
				"The target name is required.",
				"The target host is required.",
				"At least one configuration source is required.",
				"The retry intervals must be positive.",
			],
			OrchestrationInputValidation.ValidateBackup(input));
	}

	/// <summary>
	/// Verifies that the fleet backup input reports the targets, the sources, the hashes, the shape and the retry policy together, and that the hashes are judged by the names they hold.
	/// </summary>
	[Fact]
	public void ValidateFleetBackup_SeveralFaults_ReportsEveryOne()
	{
		// Arrange
		FleetBackupInputV2 input = new([_target, _target])
		{
			Sources = [(DeviceConfigSource)42],
			PreviousHashes = new Dictionary<string, string> { ["r1"] = "AA", ["R1"] = "BB" },
			ContinueAsNewEvery = 0,
			Retry = _badRetry,
		};

		// Act & Assert
		Assert.Equal(
			[
				"Target #1 repeats the name of an earlier target; names must be unique.",
				"A configuration source is not recognized.",
				"The previous hashes hold two device names that differ only by case; device names are compared case-insensitively, so each device may appear once.",
				"The continue-as-new interval must be at least 1 device.",
				"The retry policy needs at least one attempt.",
				"The retry backoff coefficient must be a finite number of at least 1.",
			],
			OrchestrationInputValidation.ValidateFleetBackup(input));
	}

	/// <summary>
	/// Verifies that the scheduled backup input adds the interval and the iteration limit to the faults of the fleet backup, and reports all of them.
	/// </summary>
	[Fact]
	public void ValidateScheduledBackup_SeveralFaults_ReportsEveryOne()
	{
		// Arrange
		FleetScheduledBackupInputV2 input = new(_targets) { Interval = TimeSpan.Zero, MaxIterations = 0, MaxParallel = 0 };

		// Act & Assert
		Assert.Equal(
			[
				"The wave size (maximum parallelism) must be at least 1.",
				"The polling intervals must be positive.",
				"MaxIterations must be at least 1 or null.",
			],
			OrchestrationInputValidation.ValidateScheduledBackup(input));
	}

	/// <summary>
	/// Verifies that the push input reports the target, the change (and everything in it) and the retry policy together, and that a missing change is one problem.
	/// </summary>
	[Fact]
	public void ValidateConfigPush_SeveralFaults_ReportsEveryOne_AndAMissingChangeIsOneProblem()
	{
		// Act
		IReadOnlyList<string> faulty = OrchestrationInputValidation.ValidateConfigPush(new ConfigPushInputV2(_nameless, new ConfigChangeV2([" "]) { CommitTimeout = TimeSpan.FromSeconds(-1) }) { Retry = _badRetry });
		IReadOnlyList<string> missing = OrchestrationInputValidation.ValidateConfigPush(new ConfigPushInputV2(_target, null!));

		// Assert
		Assert.Equal(
			[
				"The target name is required.",
				"The target host is required.",
				"Line #0 of the change commands is blank.",
				"The commit timeout must not be negative.",
				"The retry policy needs at least one attempt.",
				"The retry backoff coefficient must be a finite number of at least 1.",
			],
			faulty);
		Assert.Equal(["The change is required."], missing);
	}

	/// <summary>
	/// Verifies that the fleet push input reports the targets, the change, the shape (with its pause) and the retry policy together.
	/// </summary>
	[Fact]
	public void ValidateFleetPush_SeveralFaults_ReportsEveryOne()
	{
		// Arrange
		FleetPushInputV2 input = new([], null!) { CanaryCount = -1, PauseBetweenWaves = TimeSpan.FromSeconds(-1), Retry = _badRetry };

		// Act & Assert
		Assert.Equal(
			[
				"At least one target is required.",
				"The change is required.",
				"The canary count must not be negative.",
				"The pause between waves must not be negative.",
				"The retry policy needs at least one attempt.",
				"The retry backoff coefficient must be a finite number of at least 1.",
			],
			OrchestrationInputValidation.ValidateFleetPush(input));
	}

	/// <summary>
	/// Verifies that the port-down input reports the target, the interfaces, the actions, every span of the schedule, the patterns and the retry policy together.
	/// </summary>
	[Fact]
	public void ValidatePortDown_SeveralFaults_ReportsEveryOne()
	{
		// Arrange
		PortDownInputV2 input = new(_nameless, ["Gi0/1; reload", "gi0/2", "GI0/2"])
		{
			Actions = (PortDownActions)0,
			MaxBounceAttempts = 4,
			HoldDown = TimeSpan.FromSeconds(-1),
			RecoveryTimeout = TimeSpan.Zero,
			AllowPatterns = ["("],
			DenyPatterns = ["["],
			Retry = _badRetry,
		};

		// Act & Assert
		Assert.Equal(
			[
				"The target name is required.",
				"The target host is required.",
				"Interface #0 is not a valid interface name.",
				"Interface #2 repeats the name of an earlier interface; names must be unique.",
				"The actions must be Diagnose, Remediate, or DiagnoseAndRemediate.",
				"The maximum bounce attempts must be between 1 and 3.",
				"The hold-down must not be negative.",
				"The recovery timeout must be positive.",
				"The allow pattern #0 is not a valid regular expression.",
				"The deny pattern #0 is not a valid regular expression.",
				"The retry policy needs at least one attempt.",
				"The retry backoff coefficient must be a finite number of at least 1.",
			],
			OrchestrationInputValidation.ValidatePortDown(input));
	}

	/// <summary>
	/// Verifies that a badly broken input reports at most <see cref="NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES"/> problems, so that the failure reason stays bounded.
	/// </summary>
	[Fact]
	public void ValidateFleetRun_MoreProblemsThanTheBound_ReportsTheBound()
	{
		// Arrange
		DeviceTargetV2[] broken = [.. Enumerable.Range(0, 30).Select(static index => new DeviceTargetV2(index.ToString(CultureInfo.InvariantCulture), ""))];

		// Act
		IReadOnlyList<string> problems = OrchestrationInputValidation.ValidateFleetRun(new FleetRunInputV2(broken, _spec));

		// Assert
		Assert.Equal(NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES, problems.Count);
		Assert.Equal("Target #0: The target host is required.", problems[0]);
	}

	/// <summary>
	/// Verifies that no message echoes a host, a command, a pattern or an interface name from the input.
	/// </summary>
	[Fact]
	public void Messages_NeverEchoTheValuesOfTheInput()
	{
		// Arrange
		PortDownInputV2 input = new(new DeviceTargetV2("secret-name", " "), ["secret-iface;x"]) { AllowPatterns = ["(secret-pattern"] };

		// Act
		string joined = string.Join(' ', OrchestrationInputValidation.ValidatePortDown(input));

		// Assert
		Assert.NotEmpty(joined);
		Assert.DoesNotContain("secret", joined, StringComparison.Ordinal);
	}

	#endregion
}
