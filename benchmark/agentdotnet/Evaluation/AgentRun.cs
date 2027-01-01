// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// One run of an agent on one of the fixed tasks.
/// </summary>
internal sealed record AgentRun
{
	/// <summary>
	/// The mode in which the agent has the tool.
	/// </summary>
	public const string WITH = "with";

	/// <summary>
	/// The mode in which the agent has only the plain workflow.
	/// </summary>
	public const string WITHOUT = "without";

	/// <summary>
	/// Gets the ids of the tasks that the read-me of the harness describes, in its order.
	/// </summary>
	/// <value>The task ids.</value>
	public static IReadOnlyList<string> Tasks { get; } =
		["compile-error", "signature-change", "failing-test", "foundation-change", "schema-change"];

	/// <summary>
	/// Gets the task.
	/// </summary>
	/// <value>One of <see cref="Tasks"/>.</value>
	public required string Task { get; init; }

	/// <summary>
	/// Gets the mode.
	/// </summary>
	/// <value><see cref="WITH"/> or <see cref="WITHOUT"/>.</value>
	public required string Mode { get; init; }

	/// <summary>
	/// Gets the model.
	/// </summary>
	/// <value>The model id.</value>
	public required string Model { get; init; }

	/// <summary>
	/// Gets the effort.
	/// </summary>
	/// <value>The effort level.</value>
	public required string Effort { get; init; }

	/// <summary>
	/// Gets the number of turns the agent took.
	/// </summary>
	/// <value>The iterations.</value>
	public required int Iterations { get; init; }

	/// <summary>
	/// Gets the input tokens, cached ones included.
	/// </summary>
	/// <value>The input tokens.</value>
	public required long InputTokens { get; init; }

	/// <summary>
	/// Gets the output tokens.
	/// </summary>
	/// <value>The output tokens.</value>
	public required long OutputTokens { get; init; }

	/// <summary>
	/// Gets whether the success check of the task passed.
	/// </summary>
	/// <value><see langword="true"/> when it passed.</value>
	public required bool Success { get; init; }

	/// <summary>
	/// Gets the commit the start state was built on.
	/// </summary>
	/// <value>The commit hash.</value>
	public required string Commit { get; init; }
}
