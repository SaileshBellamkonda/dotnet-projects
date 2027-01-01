// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// One measured run, with what is needed to compare it with another.
/// </summary>
internal sealed record Measurement
{
	/// <summary>
	/// Gets the scenario name, or <c>command</c> for a command given as it is.
	/// </summary>
	/// <value>The scenario.</value>
	public required string Scenario { get; init; }

	/// <summary>
	/// Gets the measured command without its prefix.
	/// </summary>
	/// <value>The program followed by its arguments.</value>
	public required IReadOnlyList<string> Command { get; init; }

	/// <summary>
	/// Gets the command put before the measured one, such as a build gate.
	/// </summary>
	/// <value>The prefix arguments; empty when there was none.</value>
	public required IReadOnlyList<string> Prefix { get; init; }

	/// <summary>
	/// Gets the exit code.
	/// </summary>
	/// <value>The exit code of the process.</value>
	public required int ExitCode { get; init; }

	/// <summary>
	/// Gets the wall time, the time spent in the prefix included.
	/// </summary>
	/// <value>The seconds.</value>
	public required double Seconds { get; init; }

	/// <summary>
	/// Gets the size of the output.
	/// </summary>
	/// <value>The bytes of standard output and standard error.</value>
	public required long OutputBytes { get; init; }

	/// <summary>
	/// Gets the length of the output.
	/// </summary>
	/// <value>The lines of standard output and standard error.</value>
	public required long OutputLines { get; init; }

	/// <summary>
	/// Gets the machine name.
	/// </summary>
	/// <value>The machine.</value>
	public required string Machine { get; init; }

	/// <summary>
	/// Gets the operating system.
	/// </summary>
	/// <value>The operating system description.</value>
	public required string OperatingSystem { get; init; }

	/// <summary>
	/// Gets the number of processors the harness sees.
	/// </summary>
	/// <value>The processor count.</value>
	public required int ProcessorCount { get; init; }

	/// <summary>
	/// Gets the parallelism cap the command inherited.
	/// </summary>
	/// <value>The value of <c>DOTNET_PROCESSOR_COUNT</c>, or <see langword="null"/> when it is not set.</value>
	public required string? ProcessorCap { get; init; }

	/// <summary>
	/// Gets the commit of the working directory.
	/// </summary>
	/// <value>The commit hash, or <c>unknown</c>.</value>
	public required string Commit { get; init; }

	/// <summary>
	/// Gets the build configuration.
	/// </summary>
	/// <value>The configuration, or <see langword="null"/> when a command was given without one.</value>
	public required string? Configuration { get; init; }
}
