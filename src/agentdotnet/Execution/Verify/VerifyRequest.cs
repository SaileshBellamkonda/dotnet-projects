// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Represents which property and concurrency tests to run, and what to replay.
/// </summary>
public sealed record VerifyRequest
{
	/// <summary>Gets the folder to start from; its git work tree is the workspace.</summary>
	/// <value>The folder path.</value>
	public required string Directory { get; init; }

	/// <summary>Gets the solution, solution filter or project that the affected tests are selected from.</summary>
	/// <value>A path, or <see langword="null"/> to take the only solution of the folder or of a folder above it.</value>
	public string? SolutionPath { get; init; }

	/// <summary>Gets the commit, branch or tag to compare with.</summary>
	/// <value>The ref, or <see langword="null"/> for the uncommitted changes only.</value>
	public string? BaseRef { get; init; }

	/// <summary>Gets the only test project to run.</summary>
	/// <value>A path inside the workspace, or <see langword="null"/> to run the affected test projects.</value>
	public string? ProjectPath { get; init; }

	/// <summary>Gets the only test method to run.</summary>
	/// <value>The class and method name, or <see langword="null"/> to run every test.</value>
	public string? Test { get; init; }

	/// <summary>Gets the CsCheck seed to replay; needs <see cref="ProjectPath"/> and <see cref="Test"/>.</summary>
	/// <value>The seed, or <see langword="null"/>.</value>
	public string? Seed { get; init; }

	/// <summary>Gets the Coyote trace to replay; needs <see cref="ProjectPath"/> and <see cref="Test"/>.</summary>
	/// <value>A file inside the workspace, or <see langword="null"/>.</value>
	public string? TracePath { get; init; }

	/// <summary>Gets the command prefix, the parallelism cap and the configuration.</summary>
	/// <value>The settings.</value>
	public ExecutionSettings Settings { get; init; } = new();

	/// <summary>Gets the folder of the logs and test results.</summary>
	/// <value>The folder path, or <see langword="null"/> for a folder of the user's application data.</value>
	public string? StateFolder { get; init; }
}
