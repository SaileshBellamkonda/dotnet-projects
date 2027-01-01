// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Diagnostics;

/// <summary>
/// Combines outcomes into one.
/// </summary>
public static class CheckOutcomeRules
{
	/// <summary>
	/// Combines outcomes: <see cref="CheckOutcome.Findings"/> wins over <see cref="CheckOutcome.NotRun"/>, which wins over
	/// <see cref="CheckOutcome.Unknown"/>, which wins over <see cref="CheckOutcome.Clean"/>.
	/// </summary>
	/// <param name="outcomes">The outcomes to combine.</param>
	/// <returns>The strongest outcome, or <see cref="CheckOutcome.Clean"/> when <paramref name="outcomes"/> is empty.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when an element of <paramref name="outcomes"/> is not a defined value.</exception>
	public static CheckOutcome Combine(params ReadOnlySpan<CheckOutcome> outcomes)
	{
		CheckOutcome combined = CheckOutcome.Clean;
		foreach (CheckOutcome outcome in outcomes)
		{
			if (Rank(outcome) > Rank(combined))
			{
				combined = outcome;
			}
		}

		return combined;
	}

	/// <summary>
	/// Gets the outcome that one diagnostic of a severity stands for.
	/// </summary>
	/// <param name="severity">The severity of the diagnostic.</param>
	/// <returns><see cref="CheckOutcome.Findings"/> for a warning or an error, otherwise <see cref="CheckOutcome.Clean"/>.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="severity"/> is not a defined value.</exception>
	public static CheckOutcome FromSeverity(BuildSeverity severity) => severity switch
	{
		BuildSeverity.Info => CheckOutcome.Clean,
		BuildSeverity.Warning or BuildSeverity.Error => CheckOutcome.Findings,
		_ => throw new ArgumentOutOfRangeException(nameof(severity), severity, message: null),
	};

	internal static CheckOutcome Combine(CheckOutcome status, IReadOnlyList<BuildDiagnostic> diagnostics)
	{
		CheckOutcome combined = Combine(status);
		foreach (BuildDiagnostic diagnostic in diagnostics)
		{
			combined = Combine(combined, FromSeverity(diagnostic.Severity));
		}

		return combined;
	}

	private static int Rank(CheckOutcome outcome) => outcome switch
	{
		CheckOutcome.Clean => 0,
		CheckOutcome.Unknown => 1,
		CheckOutcome.NotRun => 2,
		CheckOutcome.Findings => 3,
		_ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, message: null),
	};
}
