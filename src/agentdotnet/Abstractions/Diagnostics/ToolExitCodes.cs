// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Diagnostics;

/// <summary>
/// Defines the exit codes of the <c>agentdotnet</c> tool.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
public static class ToolExitCodes
{
	/// <summary>The check found nothing.</summary>
	public const int CLEAN = 0;

	/// <summary>The check has findings.</summary>
	public const int FINDINGS = 1;

	/// <summary>The command line was wrong.</summary>
	public const int USAGE_ERROR = 2;

	/// <summary>The result is not known.</summary>
	public const int UNKNOWN = 3;

	/// <summary>The build or test could not run.</summary>
	public const int NOT_RUN = 4;

	/// <summary>
	/// Gets the exit code of an outcome.
	/// </summary>
	/// <param name="outcome">The outcome of the command.</param>
	/// <returns>The exit code that stands for <paramref name="outcome"/>.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="outcome"/> is not a defined value.</exception>
	public static int FromOutcome(CheckOutcome outcome) => outcome switch
	{
		CheckOutcome.Clean => CLEAN,
		CheckOutcome.Findings => FINDINGS,
		CheckOutcome.Unknown => UNKNOWN,
		CheckOutcome.NotRun => NOT_RUN,
		_ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, message: null),
	};
}
