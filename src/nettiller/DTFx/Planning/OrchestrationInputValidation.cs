// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Validates the input of each orchestration as a whole and reports every problem, before anything is scheduled.
/// </summary>
/// <remarks>
/// <para>
/// Each method returns every problem it found, at most <see cref="NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES"/>, in a fixed order (the order of the checks of the input's members), so that a caller fixes
/// everything in one go; the list is empty when the input is valid. An orchestration passes the list to <c>NetTillerOrchestrationSupport.Require</c>, which throws one <see cref="ArgumentException"/>
/// whose message joins the problems (<see cref="DeviceRequestValidation.Join"/>), as <c>TicketDedupValidation</c> does for the ticket-dedup orchestration. The checks of one member are those of
/// <see cref="FleetInputValidation"/> and <see cref="PortDownInputValidation"/>.
/// </para>
/// <para>
/// A member that is absent (the command specification, the change, the verification) is one problem, and the checks of what it holds are skipped, so that no check runs on a value that is not
/// there. The messages never echo a host name, a command, a pattern or an interface name.
/// </para>
/// </remarks>
internal static class OrchestrationInputValidation
{
	/// <summary>
	/// Validates the input of the device wait orchestration.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <returns>The problems found; empty when the input is valid.</returns>
	public static IReadOnlyList<string> ValidateWait(DeviceWaitInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(input);

		ValidationProblems problems = new();
		FleetInputValidation.CollectTarget(input.Target, string.Empty, problems);
		FleetInputValidation.CollectSchedule(input.Interval, input.BackoffCoefficient, input.MaxInterval, input.Timeout, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Validates the input of the device command run orchestration.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <returns>The problems found; empty when the input is valid.</returns>
	public static IReadOnlyList<string> ValidateRun(DeviceRunInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(input);

		ValidationProblems problems = new();
		FleetInputValidation.CollectTarget(input.Target, string.Empty, problems);
		CollectSpec(input.Spec, problems);
		FleetInputValidation.CollectRetry(input.Retry, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Validates the input of the fleet command run orchestration.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <returns>The problems found; empty when the input is valid.</returns>
	public static IReadOnlyList<string> ValidateFleetRun(FleetRunInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(input);

		ValidationProblems problems = new();
		FleetInputValidation.CollectTargets(input.Targets, problems);
		CollectSpec(input.Spec, problems);
		FleetInputValidation.CollectFleetShape(input.MaxParallel, 0, input.MaxFailurePercent, input.ContinueAsNewEvery, TimeSpan.Zero, problems);
		FleetInputValidation.CollectRetry(input.Retry, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Validates the input of the configuration backup orchestration.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <returns>The problems found; empty when the input is valid.</returns>
	public static IReadOnlyList<string> ValidateBackup(ConfigBackupInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(input);

		ValidationProblems problems = new();
		FleetInputValidation.CollectTarget(input.Target, string.Empty, problems);
		FleetInputValidation.CollectSources(input.Sources, problems);
		FleetInputValidation.CollectRetry(input.Retry, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Validates the input of the fleet backup orchestration.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <returns>The problems found; empty when the input is valid.</returns>
	public static IReadOnlyList<string> ValidateFleetBackup(FleetBackupInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(input);

		ValidationProblems problems = new();
		FleetInputValidation.CollectTargets(input.Targets, problems);
		FleetInputValidation.CollectSources(input.Sources, problems);
		FleetInputValidation.CollectPreviousHashes(input.PreviousHashes, problems);
		FleetInputValidation.CollectFleetShape(input.MaxParallel, 0, input.MaxFailurePercent, input.ContinueAsNewEvery, TimeSpan.Zero, problems);
		FleetInputValidation.CollectRetry(input.Retry, problems);
		FleetInputValidation.CollectTextLimit(input.IncludeText, input.Targets, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Validates the input of the scheduled fleet backup orchestration.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <returns>The problems found; empty when the input is valid.</returns>
	public static IReadOnlyList<string> ValidateScheduledBackup(FleetScheduledBackupInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(input);

		ValidationProblems problems = new();
		FleetInputValidation.CollectTargets(input.Targets, problems);
		FleetInputValidation.CollectSources(input.Sources, problems);
		FleetInputValidation.CollectPreviousHashes(input.PreviousHashes, problems);
		FleetInputValidation.CollectFleetShape(input.MaxParallel, 0, input.MaxFailurePercent, input.ContinueAsNewEvery, TimeSpan.Zero, problems);
		FleetInputValidation.CollectRetry(input.Retry, problems);
		FleetInputValidation.CollectTextLimit(input.IncludeText, input.Targets, problems);
		FleetInputValidation.CollectSchedule(input.Interval, 1.0, input.Interval, TimeSpan.Zero, problems);

		if (input.MaxIterations is < 1)
		{
			problems.Add("MaxIterations must be at least 1 or null.");
		}

		return problems.Messages;
	}

	/// <summary>
	/// Validates the input of the configuration push orchestration.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <returns>The problems found; empty when the input is valid.</returns>
	public static IReadOnlyList<string> ValidateConfigPush(ConfigPushInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(input);

		ValidationProblems problems = new();
		FleetInputValidation.CollectTarget(input.Target, string.Empty, problems);
		FleetInputValidation.CollectChange(input.Change, problems);
		FleetInputValidation.CollectRetry(input.Retry, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Validates the input of the fleet push orchestration.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <returns>The problems found; empty when the input is valid.</returns>
	public static IReadOnlyList<string> ValidateFleetPush(FleetPushInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(input);

		ValidationProblems problems = new();
		FleetInputValidation.CollectTargets(input.Targets, problems);
		FleetInputValidation.CollectChange(input.Change, problems);
		FleetInputValidation.CollectFleetShape(input.WaveSize, input.CanaryCount, input.MaxFailurePercent, input.ContinueAsNewEvery, input.PauseBetweenWaves, problems);
		FleetInputValidation.CollectRetry(input.Retry, problems);
		return problems.Messages;
	}

	/// <summary>
	/// Validates the input of the port-down orchestration.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <returns>The problems found; empty when the input is valid.</returns>
	public static IReadOnlyList<string> ValidatePortDown(PortDownInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(input);

		ValidationProblems problems = new();
		FleetInputValidation.CollectTarget(input.Target, string.Empty, problems);
		PortDownInputValidation.CollectInterfaces(input.Interfaces, problems);
		problems.Add(PortDownInputValidation.ValidateActions(input.Actions));
		PortDownInputValidation.CollectSchedule(input, problems);
		PortDownInputValidation.CollectPolicy(input, problems);
		FleetInputValidation.CollectRetry(input.Retry, problems);
		return problems.Messages;
	}

	private static void CollectSpec(CommandRunSpecV2? spec, ValidationProblems problems)
	{
		if (spec is null)
		{
			problems.Add("The command specification is required.");
			return;
		}

		FleetInputValidation.CollectCommands(spec.Commands, "the command list", allowEmpty: false, problems);
		FleetInputValidation.CollectReadTimeout(spec.ReadTimeout, "command read timeout", problems);
	}
}
