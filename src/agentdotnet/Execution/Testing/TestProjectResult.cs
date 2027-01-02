// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Represents the run of one test project.
/// </summary>
public sealed record TestProjectResult
{
	/// <summary>Gets the project.</summary>
	/// <value>The project file path.</value>
	public required string Project { get; init; }

	/// <summary>Gets the outcome; failed tests are findings, and a run that executed nothing is not run.</summary>
	/// <value>The outcome.</value>
	public required CheckOutcome Outcome { get; init; }

	/// <summary>Gets why the outcome is not clean, when the failures do not say it.</summary>
	/// <value>The explanation, or <see langword="null"/>.</value>
	public string? Detail { get; init; }

	/// <summary>Gets the number of passed tests.</summary>
	/// <value>The count, or <see langword="null"/> when no report gave it.</value>
	public int? Passed { get; init; }

	/// <summary>Gets the number of failed tests.</summary>
	/// <value>The count, or <see langword="null"/> when no report gave it.</value>
	public int? Failed { get; init; }

	/// <summary>Gets the number of skipped tests.</summary>
	/// <value>The count, or <see langword="null"/> when no report gave it.</value>
	public int? Skipped { get; init; }

	/// <summary>Gets the excluded traits, whose tests were not run.</summary>
	/// <value>The traits; not empty means that the outcome is never clean.</value>
	public IReadOnlyList<string> NotRunTraits { get; init; } = [];

	/// <summary>Gets the first failures.</summary>
	/// <value>The failures.</value>
	public IReadOnlyList<TestFailure> Failures { get; init; } = [];

	/// <summary>Gets the number of failures that <see cref="Failures"/> leaves out.</summary>
	/// <value>The count.</value>
	public int OmittedFailures { get; init; }

	/// <summary>Gets the exit code of the test command.</summary>
	/// <value>The exit code, or <see langword="null"/> when the command did not run to its end.</value>
	public int? ExitCode { get; init; }

	/// <summary>Gets the log of the run.</summary>
	/// <value>The file path, or <see langword="null"/> when the run never started.</value>
	public string? LogPath { get; init; }

	/// <summary>Gets how long the run took.</summary>
	/// <value>The seconds, or <see langword="null"/> when the project was not run.</value>
	public double? Seconds { get; init; }
}
