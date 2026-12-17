// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Validates orchestration inputs before anything is scheduled, so a bad input fails fast with a clear message.
/// </summary>
/// <remarks>
/// <para>
/// Every check comes in two forms. The <c>Validate…</c> form returns <see langword="null"/> when the value is valid, otherwise the first problem. The <c>Collect…</c> form adds every problem it finds to a
/// <see cref="ValidationProblems"/> collector, in the order the first-problem form meets them (the first-problem form is the first entry of the collecting one), so that
/// <see cref="WorkflowInputValidation"/> can report everything wrong with an input in one go. A message is safe to surface: it never contains a host name or another value from the input beyond counts and
/// indexes.
/// </para>
/// <para>
/// A check that cannot make sense of a value (a list that is absent or over its cap) reports that and skips the checks of the elements, so a broken input is never judged by a check that depends on it.
/// </para>
/// </remarks>
internal static class FleetInputValidation
{
	private static readonly TimeSpan _maxTimerSpan = TimeSpan.FromDays(NetTillerWorkflowConstants.MAX_TIMER_DAYS);
	private static readonly TimeSpan _maxDeviceTimeout = TimeSpan.FromMilliseconds(NetTillerWorkflowConstants.MAX_DEVICE_TIMEOUT_MILLISECONDS);

	/// <summary>
	/// Validates a single target.
	/// </summary>
	/// <param name="target">The target.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	public static string? ValidateTarget(DeviceTargetV2? target)
		=> ValidationProblems.First(problems => CollectTarget(target, string.Empty, problems));

	/// <summary>
	/// Checks a single target and reports every problem.
	/// </summary>
	/// <param name="target">The target.</param>
	/// <param name="prefix">The text that locates the target in a list, for example <c>Target #2: </c>; empty for a lone target.</param>
	/// <param name="problems">Receives the problems.</param>
	public static void CollectTarget(DeviceTargetV2? target, string prefix, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(prefix);
		ArgumentNullException.ThrowIfNull(problems);

		if (target is null)
		{
			problems.Add(prefix, "The target is required.");
			return;
		}

		if (string.IsNullOrWhiteSpace(target.Name))
		{
			problems.Add(prefix, "The target name is required.");
		}

		if (string.IsNullOrWhiteSpace(target.Host))
		{
			problems.Add(prefix, "The target host is required.");
		}

		if (target.EnterSequence is { } enterSequence && !DeviceRequestValidation.IsEnterSequence(enterSequence))
		{
			problems.Add(prefix, "The target " + DeviceRequestValidation.EnterSequenceRequirement);
		}
	}

	/// <summary>
	/// Validates a fleet's target list: not empty, within the cap, every target valid, and every name unique.
	/// </summary>
	/// <param name="targets">The targets.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	public static string? ValidateTargets(IReadOnlyList<DeviceTargetV2>? targets)
		=> ValidationProblems.First(problems => CollectTargets(targets, problems));

	/// <summary>
	/// Checks a fleet's target list and reports every problem.
	/// </summary>
	/// <param name="targets">The targets.</param>
	/// <param name="problems">Receives the problems.</param>
	public static void CollectTargets(IReadOnlyList<DeviceTargetV2>? targets, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		if (targets is null || targets.Count == 0)
		{
			problems.Add("At least one target is required.");
			return;
		}

		if (targets.Count > NetTillerWorkflowConstants.MAX_FLEET_TARGETS)
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"A fleet run accepts at most {NetTillerWorkflowConstants.MAX_FLEET_TARGETS} targets but {targets.Count} were supplied."));
			return;
		}

		HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
		for (int index = 0; index < targets.Count; index++)
		{
			int before = problems.Reported;
			CollectTarget(targets[index], string.Create(CultureInfo.InvariantCulture, $"Target #{index}: "), problems);

			// A target that is not valid has no name that can be compared with the others.
			if (problems.Reported == before && !names.Add(targets[index].Name))
			{
				problems.Add(string.Create(CultureInfo.InvariantCulture, $"Target #{index} repeats the name of an earlier target; names must be unique."));
			}
		}
	}

	/// <summary>
	/// Validates that a fleet backup that asks for the configuration text names no more devices than <see cref="NetTillerWorkflowConstants.MAX_FLEET_TEXT_TARGETS"/>.
	/// </summary>
	/// <param name="includeText">Whether the backup asks for the configuration text.</param>
	/// <param name="targets">The targets.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	public static string? ValidateTextLimit(bool includeText, IReadOnlyList<DeviceTargetV2>? targets)
		=> ValidationProblems.First(problems => CollectTextLimit(includeText, targets, problems));

	/// <summary>
	/// Checks that a fleet backup that asks for the configuration text names no more devices than <see cref="NetTillerWorkflowConstants.MAX_FLEET_TEXT_TARGETS"/> and reports the problem.
	/// </summary>
	/// <param name="includeText">Whether the backup asks for the configuration text.</param>
	/// <param name="targets">The targets; a missing list is left to <see cref="CollectTargets"/>.</param>
	/// <param name="problems">Receives the problems.</param>
	/// <remarks>The text of every device is carried in the progress through every <c>ContinueAsNew</c>, so the limit is much lower than the cap of a run that returns hashes only.</remarks>
	public static void CollectTextLimit(bool includeText, IReadOnlyList<DeviceTargetV2>? targets, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		if (includeText && targets is not null && targets.Count > NetTillerWorkflowConstants.MAX_FLEET_TEXT_TARGETS)
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"A fleet backup that includes the configuration text accepts at most {NetTillerWorkflowConstants.MAX_FLEET_TEXT_TARGETS} targets but {targets.Count} were supplied."));
		}
	}

	/// <summary>
	/// Validates a list of command lines.
	/// </summary>
	/// <param name="commands">The lines.</param>
	/// <param name="description">A label for the message, for example <c>commands</c>.</param>
	/// <param name="allowEmpty">Whether an empty list is valid.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	public static string? ValidateCommands(IReadOnlyList<string>? commands, string description, bool allowEmpty = false)
		=> ValidationProblems.First(problems => CollectCommands(commands, description, allowEmpty, problems));

	/// <summary>
	/// Checks a list of command lines and reports every problem.
	/// </summary>
	/// <param name="commands">The lines.</param>
	/// <param name="description">A label for the message, for example <c>commands</c>.</param>
	/// <param name="allowEmpty">Whether an empty list is valid.</param>
	/// <param name="problems">Receives the problems.</param>
	public static void CollectCommands(IReadOnlyList<string>? commands, string description, bool allowEmpty, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		if (commands is null || (!allowEmpty && commands.Count == 0))
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"At least one line is required in {description}."));
			return;
		}

		for (int index = 0; index < commands.Count; index++)
		{
			if (string.IsNullOrWhiteSpace(commands[index]))
			{
				problems.Add(string.Create(CultureInfo.InvariantCulture, $"Line #{index} of {description} is blank."));
			}
		}
	}

	/// <summary>
	/// Validates the hashes a backup run compares against: no two device names may differ only by case.
	/// </summary>
	/// <param name="hashes">The previous hashes by device name, or <see langword="null"/> for none.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	/// <remarks>
	/// The backup orchestrations compare device names case-insensitively (like the fleet's target names), so two entries that differ only by case cannot
	/// be told apart, and copying them into a case-insensitive map would throw halfway through the run. The message never contains a device name.
	/// </remarks>
	public static string? ValidatePreviousHashes(IReadOnlyDictionary<string, string>? hashes)
		=> ValidationProblems.First(problems => CollectPreviousHashes(hashes, problems));

	/// <summary>
	/// Checks the hashes a backup run compares against and reports the problem.
	/// </summary>
	/// <param name="hashes">The previous hashes by device name, or <see langword="null"/> for none.</param>
	/// <param name="problems">Receives the problem.</param>
	public static void CollectPreviousHashes(IReadOnlyDictionary<string, string>? hashes, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		if (hashes is null || hashes.Count < 2)
		{
			return;
		}

		HashSet<string> names = new(hashes.Count, StringComparer.OrdinalIgnoreCase);
		foreach (string name in hashes.Keys)
		{
			if (!names.Add(name))
			{
				problems.Add("The previous hashes hold two device names that differ only by case; device names are compared case-insensitively, so each device may appear once.");
				return;
			}
		}
	}

	/// <summary>
	/// Validates a read timeout that an activity passes to the device: not negative (zero means no limit, as it does in Core) and at most
	/// <see cref="NetTillerWorkflowConstants.MAX_DEVICE_TIMEOUT_MILLISECONDS"/> milliseconds.
	/// </summary>
	/// <param name="readTimeout">The timeout, or <see langword="null"/> for the worker's default.</param>
	/// <param name="description">A label for the message, for example <c>the command read timeout</c>.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	/// <remarks>The activities reject a negative value as well; checking it here fails the orchestration before any activity is scheduled.</remarks>
	public static string? ValidateReadTimeout(TimeSpan? readTimeout, string description)
		=> ValidationProblems.First(problems => CollectReadTimeout(readTimeout, description, problems));

	/// <summary>
	/// Checks a read timeout that a step passes to the device and reports the problem.
	/// </summary>
	/// <param name="readTimeout">The timeout, or <see langword="null"/> for the worker's default.</param>
	/// <param name="description">A label for the message, for example <c>the command read timeout</c>.</param>
	/// <param name="problems">Receives the problem.</param>
	public static void CollectReadTimeout(TimeSpan? readTimeout, string description, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		if (readTimeout is not { } timeout)
		{
			return;
		}

		if (timeout < TimeSpan.Zero)
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"The {description} must not be negative."));
		}
		else if (timeout > _maxDeviceTimeout)
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"The {description} must not exceed {NetTillerWorkflowConstants.MAX_DEVICE_TIMEOUT_MILLISECONDS} milliseconds."));
		}
	}

	/// <summary>
	/// Validates the concurrency and pacing numbers of a fleet run.
	/// </summary>
	/// <param name="waveSize">The wave size (or maximum parallelism); at least 1.</param>
	/// <param name="canaryCount">The canary count; at least 0.</param>
	/// <param name="maxFailurePercent">The failure budget percentage; 0 to 100.</param>
	/// <param name="continueAsNewEvery">The number of devices per execution; at least 1.</param>
	/// <param name="pause">The pause between waves; not negative.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	public static string? ValidateFleetShape(int waveSize, int canaryCount, int maxFailurePercent, int continueAsNewEvery, TimeSpan pause)
		=> ValidationProblems.First(problems => CollectFleetShape(waveSize, canaryCount, maxFailurePercent, continueAsNewEvery, pause, problems));

	/// <summary>
	/// Checks the concurrency and pacing numbers of a fleet run and reports every problem.
	/// </summary>
	/// <param name="waveSize">The wave size (or maximum parallelism); at least 1.</param>
	/// <param name="canaryCount">The canary count; at least 0.</param>
	/// <param name="maxFailurePercent">The failure budget percentage; 0 to 100.</param>
	/// <param name="continueAsNewEvery">The number of devices per execution; at least 1.</param>
	/// <param name="pause">The pause between waves; not negative.</param>
	/// <param name="problems">Receives the problems.</param>
	public static void CollectFleetShape(int waveSize, int canaryCount, int maxFailurePercent, int continueAsNewEvery, TimeSpan pause, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		if (waveSize < 1)
		{
			problems.Add("The wave size (maximum parallelism) must be at least 1.");
		}

		if (canaryCount < 0)
		{
			problems.Add("The canary count must not be negative.");
		}

		if (!FailureBudget.IsValidPercent(maxFailurePercent))
		{
			problems.Add("The maximum failure percentage must be between 0 and 100.");
		}

		if (continueAsNewEvery < 1)
		{
			problems.Add("The continue-as-new interval must be at least 1 device.");
		}

		if (pause < TimeSpan.Zero)
		{
			problems.Add("The pause between waves must not be negative.");
		}
		else if (pause > _maxTimerSpan)
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"The pause between waves must not exceed {NetTillerWorkflowConstants.MAX_TIMER_DAYS} days."));
		}
	}

	/// <summary>
	/// Validates a list of configuration sources.
	/// </summary>
	/// <param name="sources">The sources.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	public static string? ValidateSources(IReadOnlyList<DeviceConfigSource>? sources)
		=> ValidationProblems.First(problems => CollectSources(sources, problems));

	/// <summary>
	/// Checks a list of configuration sources and reports the problem.
	/// </summary>
	/// <param name="sources">The sources.</param>
	/// <param name="problems">Receives the problem.</param>
	public static void CollectSources(IReadOnlyList<DeviceConfigSource>? sources, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		if (sources is null || sources.Count == 0)
		{
			problems.Add("At least one configuration source is required.");
		}
		else if (sources.Any(static source => !Enum.IsDefined(source)))
		{
			problems.Add("A configuration source is not recognized.");
		}
	}

	/// <summary>
	/// Validates a configuration change: its lines, rollback lines, save mode, commit timeouts, guard, and verification.
	/// </summary>
	/// <param name="change">The change.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	public static string? ValidateChange(ConfigChangeV2? change)
		=> ValidationProblems.First(problems => CollectChange(change, problems));

	/// <summary>
	/// Checks a configuration change and reports every problem: its lines, rollback lines, save mode, commit timeouts, guard, and verification.
	/// </summary>
	/// <param name="change">The change.</param>
	/// <param name="problems">Receives the problems.</param>
	public static void CollectChange(ConfigChangeV2? change, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		if (change is null)
		{
			problems.Add("The change is required.");
			return;
		}

		CollectCommands(change.Commands, "the change commands", allowEmpty: false, problems);
		CollectCommands(change.RollbackCommands ?? [], "the rollback commands", allowEmpty: true, problems);

		if (!Enum.IsDefined(change.SaveMode))
		{
			problems.Add("The save mode is not recognized.");
		}

		if (change.CommitTimeout is { } commitTimeout)
		{
			if (commitTimeout < TimeSpan.Zero)
			{
				problems.Add("The commit timeout must not be negative.");
			}
			else if (commitTimeout > _maxDeviceTimeout)
			{
				problems.Add(string.Create(CultureInfo.InvariantCulture, $"The commit timeout must not exceed {NetTillerWorkflowConstants.MAX_DEVICE_TIMEOUT_MILLISECONDS} milliseconds."));
			}
		}

		if (change.CommitReconcileTimeout < TimeSpan.Zero)
		{
			problems.Add("The commit reconcile timeout must not be negative.");
		}
		else if (change.CommitReconcileTimeout > _maxTimerSpan)
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"The commit reconcile timeout must not exceed {NetTillerWorkflowConstants.MAX_TIMER_DAYS} days."));
		}

		CollectReadTimeout(change.ReadTimeout, "change read timeout", problems);

		if (change.Guard is { } guard)
		{
			if (string.IsNullOrWhiteSpace(guard.Command))
			{
				problems.Add("The guard command is required.");
			}

			if (!PatternEvaluator.TryValidate([guard.SkipIfMatches, guard.RequireMatches], "guard", out string? guardError))
			{
				problems.Add(guardError);
			}
		}

		if (change.Verify is { } verify)
		{
			CollectVerify(verify, problems);
		}
	}

	/// <summary>
	/// Validates a retry policy.
	/// </summary>
	/// <param name="retry">The policy, or <see langword="null"/> for the default.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	/// <remarks>The intervals are at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days, like a polling interval (see <see cref="ValidateSchedule"/>).</remarks>
	public static string? ValidateRetry(DeviceRetryPolicyV2? retry)
		=> ValidationProblems.First(problems => CollectRetry(retry, problems));

	/// <summary>
	/// Checks a retry policy and reports every problem.
	/// </summary>
	/// <param name="retry">The policy, or <see langword="null"/> for the default.</param>
	/// <param name="problems">Receives the problems.</param>
	public static void CollectRetry(DeviceRetryPolicyV2? retry, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		if (retry is null)
		{
			return;
		}

		if (retry.MaxAttempts < 1)
		{
			problems.Add("The retry policy needs at least one attempt.");
		}

		if (retry.FirstInterval <= TimeSpan.Zero || retry.MaxInterval <= TimeSpan.Zero)
		{
			problems.Add("The retry intervals must be positive.");
		}
		else if (retry.FirstInterval > _maxTimerSpan || retry.MaxInterval > _maxTimerSpan)
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"The retry intervals must not exceed {NetTillerWorkflowConstants.MAX_TIMER_DAYS} days."));
		}

		if (!double.IsFinite(retry.BackoffCoefficient) || retry.BackoffCoefficient < 1.0)
		{
			problems.Add("The retry backoff coefficient must be a finite number of at least 1.");
		}
	}

	/// <summary>
	/// Validates a polling schedule.
	/// </summary>
	/// <param name="interval">The first delay; positive, at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days.</param>
	/// <param name="coefficient">The growth factor; at least 1.</param>
	/// <param name="maxInterval">The longest delay; positive, at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days.</param>
	/// <param name="timeout">The total time; not negative, at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	/// <remarks>
	/// The bounds are a sanity check (<see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days): a durable timer that long is almost certainly a mistake (days given for seconds,
	/// for instance), and they keep <c>CurrentUtcDateTime + delay</c>, the time of a timer, far from overflow: a delay of <see cref="TimeSpan.MaxValue"/> would make the
	/// orchestration throw when it sets the timer, on the first execution and on every replay of it.
	/// </remarks>
	public static string? ValidateSchedule(TimeSpan interval, double coefficient, TimeSpan maxInterval, TimeSpan timeout)
		=> ValidationProblems.First(problems => CollectSchedule(interval, coefficient, maxInterval, timeout, problems));

	/// <summary>
	/// Checks a polling schedule and reports every problem.
	/// </summary>
	/// <param name="interval">The first delay; positive, at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days.</param>
	/// <param name="coefficient">The growth factor; at least 1.</param>
	/// <param name="maxInterval">The longest delay; positive, at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days.</param>
	/// <param name="timeout">The total time; not negative, at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days.</param>
	/// <param name="problems">Receives the problems.</param>
	public static void CollectSchedule(TimeSpan interval, double coefficient, TimeSpan maxInterval, TimeSpan timeout, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		if (interval <= TimeSpan.Zero || maxInterval <= TimeSpan.Zero)
		{
			problems.Add("The polling intervals must be positive.");
		}
		else if (interval > _maxTimerSpan || maxInterval > _maxTimerSpan)
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"The polling intervals must not exceed {NetTillerWorkflowConstants.MAX_TIMER_DAYS} days."));
		}

		if (!double.IsFinite(coefficient) || coefficient < 1.0)
		{
			problems.Add("The backoff coefficient must be a finite number of at least 1.");
		}

		if (timeout < TimeSpan.Zero)
		{
			problems.Add("The timeout must not be negative.");
		}
		else if (timeout > _maxTimerSpan)
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"The timeout must not exceed {NetTillerWorkflowConstants.MAX_TIMER_DAYS} days."));
		}
	}

	private static void CollectVerify(ConfigVerifyV2 verify, ValidationProblems problems)
	{
		CollectCommands(verify.Commands, "the verification commands", allowEmpty: false, problems);
		CollectReadTimeout(verify.ReadTimeout, "verification read timeout", problems);

		if (verify.ExpectPatterns is null)
		{
			problems.Add("The verification's expected pattern list is required (it may be empty).");
		}
		else if (!PatternEvaluator.TryValidate(verify.ExpectPatterns, "verification expect", out string? expectError, allowNullEntries: false))
		{
			problems.Add(expectError);
		}

		if (!PatternEvaluator.TryValidate(verify.ForbidPatterns, "verification forbid", out string? forbidError))
		{
			problems.Add(forbidError);
		}

		CollectSchedule(verify.Interval, verify.BackoffCoefficient, verify.MaxInterval, verify.Timeout, problems);
	}
}
