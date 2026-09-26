// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Validates the input of the port-down workflow before anything is scheduled.
/// </summary>
/// <remarks>
/// Every check comes in two forms, like those of <see cref="FleetInputValidation"/>: <c>Validate…</c> returns <see langword="null"/> when the value is valid, otherwise the first problem, and
/// <c>Collect…</c> adds every problem to a <see cref="ValidationProblems"/> collector. A message is safe to surface (it never contains an interface name or another value from the input beyond counts and
/// indexes).
/// </remarks>
internal static class PortDownInputValidation
{
	// A conservative, injection-safe interface-name grammar: a letter or digit first, then letters, digits, and the
	// punctuation real interface names use (/, ., :, _, -). Never a space, a control character, or a shell/CLI
	// metacharacter (;, |, &, `, $, quotes, angle brackets), so a name can never carry a second command. The pattern ends with \z, the very end of the text:
	// $ would also match before a final line feed, and a name with a line feed at its end would be sent as a name followed by an empty line.
	// The linear-time engine and no match timeout, because this runs in the workflow body: a timeout is a wall-clock decision that two replays of the same history could take differently.
	private static readonly Regex _interfaceNamePattern = new(@"^[A-Za-z0-9][A-Za-z0-9/.:_-]{0,63}\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, Regex.InfiniteMatchTimeout);

	private static readonly TimeSpan _maxTimerSpan = TimeSpan.FromDays(NetTillerWorkflowConstants.MAX_TIMER_DAYS);

	/// <summary>
	/// Checks a name against the safe interface-name grammar.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <returns><see langword="true"/> when <paramref name="name"/> is a valid interface name.</returns>
	public static bool IsValidInterfaceName(string? name) => !string.IsNullOrEmpty(name) && _interfaceNamePattern.IsMatch(name);

	/// <summary>
	/// Validates the interface list: not empty, within the cap, every name matches the safe grammar, and every name is
	/// unique case-insensitively.
	/// </summary>
	/// <param name="interfaces">The interface names.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	public static string? ValidateInterfaces(IReadOnlyList<string>? interfaces)
		=> ValidationProblems.First(problems => CollectInterfaces(interfaces, problems));

	/// <summary>
	/// Checks the interface list and reports every problem.
	/// </summary>
	/// <param name="interfaces">The interface names.</param>
	/// <param name="problems">Receives the problems.</param>
	public static void CollectInterfaces(IReadOnlyList<string>? interfaces, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(problems);

		if (interfaces is null || interfaces.Count == 0)
		{
			problems.Add("At least one interface is required.");
			return;
		}

		if (interfaces.Count > NetTillerWorkflowConstants.MAX_PORT_INTERFACES)
		{
			problems.Add(string.Create(CultureInfo.InvariantCulture, $"A port-down run accepts at most {NetTillerWorkflowConstants.MAX_PORT_INTERFACES} interfaces but {interfaces.Count} were supplied."));
			return;
		}

		HashSet<string> seen = new(interfaces.Count, StringComparer.OrdinalIgnoreCase);
		for (int index = 0; index < interfaces.Count; index++)
		{
			string name = interfaces[index];
			if (!IsValidInterfaceName(name))
			{
				problems.Add(string.Create(CultureInfo.InvariantCulture, $"Interface #{index} is not a valid interface name."));
			}
			else if (!seen.Add(name))
			{
				problems.Add(string.Create(CultureInfo.InvariantCulture, $"Interface #{index} repeats the name of an earlier interface; names must be unique."));
			}
		}
	}

	/// <summary>
	/// Validates the bounce and polling numbers.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	public static string? ValidateSchedule(PortDownInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(input);
		return ValidationProblems.First(problems => CollectSchedule(input, problems));
	}

	/// <summary>
	/// Checks the bounce and polling numbers and reports every problem.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <param name="problems">Receives the problems.</param>
	public static void CollectSchedule(PortDownInputV2 input, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(input);
		ArgumentNullException.ThrowIfNull(problems);

		if (input.MaxBounceAttempts is < 1 or > 3)
		{
			problems.Add("The maximum bounce attempts must be between 1 and 3.");
		}

		(TimeSpan Value, string Description)[] spans =
		[
			(input.HoldDown, "The hold-down"),
			(input.BounceDelay, "The bounce delay"),
			(input.RecoveryTimeout, "The recovery timeout"),
			(input.RecoveryInterval, "The recovery interval"),
			(input.StabilizationPeriod, "The stabilization period"),
		];

		foreach ((TimeSpan value, string description) in spans)
		{
			if (value < TimeSpan.Zero)
			{
				problems.Add(string.Create(CultureInfo.InvariantCulture, $"{description} must not be negative."));
			}
			else if (value > _maxTimerSpan)
			{
				problems.Add(string.Create(CultureInfo.InvariantCulture, $"{description} must not exceed {NetTillerWorkflowConstants.MAX_TIMER_DAYS} days."));
			}
		}

		if (input.RecoveryTimeout == TimeSpan.Zero)
		{
			problems.Add("The recovery timeout must be positive.");
		}

		if (input.RecoveryInterval == TimeSpan.Zero)
		{
			problems.Add("The recovery interval must be positive.");
		}
	}

	/// <summary>
	/// Validates <see cref="PortDownInputV2.Actions"/>.
	/// </summary>
	/// <param name="actions">The actions.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	public static string? ValidateActions(PortDownActions actions)
		=> actions is PortDownActions.Diagnose or PortDownActions.Remediate or PortDownActions.DiagnoseAndRemediate
			? null
			: "The actions must be Diagnose, Remediate, or DiagnoseAndRemediate.";

	/// <summary>
	/// Validates the allow and deny patterns.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <returns>An error message, or <see langword="null"/> when valid.</returns>
	public static string? ValidatePolicy(PortDownInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(input);
		return ValidationProblems.First(problems => CollectPolicy(input, problems));
	}

	/// <summary>
	/// Checks the allow and deny patterns and reports every problem.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <param name="problems">Receives the problems.</param>
	public static void CollectPolicy(PortDownInputV2 input, ValidationProblems problems)
	{
		ArgumentNullException.ThrowIfNull(input);
		ArgumentNullException.ThrowIfNull(problems);

		if (!PatternEvaluator.TryValidate(input.AllowPatterns, "allow", out string? allowError))
		{
			problems.Add(allowError);
		}

		if (!PatternEvaluator.TryValidate(input.DenyPatterns, "deny", out string? denyError))
		{
			problems.Add(denyError);
		}
	}
}
