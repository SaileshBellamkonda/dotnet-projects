// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Script;

/// <summary>The input of <c>Script/Run</c>.</summary>
/// <param name="Command">The name of a command in <see cref="ScriptStepOptions.Commands"/>. It is not a path.</param>
/// <param name="Arguments">
/// Arguments added after the fixed ones of the command, each passed as it is. The command has to allow them.
/// </param>
/// <param name="StandardInput">
/// The text written to the standard input of the program, or <see langword="null"/> for none. The command has to allow it.
/// The workflow history keeps the request, so it must hold no secret.
/// </param>
/// <param name="WorkingDirectory">
/// A folder below one of the allowed working roots, or <see langword="null"/> for the folder that holds the program.
/// </param>
/// <param name="Environment">Variables of the program. The command has to allow each name.</param>
/// <param name="Timeout">
/// How long the program may run, or <see langword="null"/> for the configured default. More than
/// <see cref="ScriptStepOptions.MaxTimeout"/> is refused.
/// </param>
public sealed record ScriptRunRequestV1(
	string Command,
	IReadOnlyList<string>? Arguments = null,
	string? StandardInput = null,
	string? WorkingDirectory = null,
	IReadOnlyDictionary<string, string>? Environment = null,
	TimeSpan? Timeout = null) : BaseInput
{
	/// <summary>Gets the exit codes that count as success.</summary>
	/// <value>Only <c>0</c> by default.</value>
	public IReadOnlyList<int> SuccessExitCodes { get; init; } = [0];

	/// <summary>Gets a value indicating whether another exit code fails the step.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool FailOnExitCode { get; init; } = true;

	/// <summary>Gets the key by which a program can recognize a repeated run.</summary>
	/// <value>
	/// Passed to the program as <c>GB_IDEMPOTENCY_KEY</c>, or <see langword="null"/> for none. A blank key and a control
	/// character are refused. Nothing else sets the variable.
	/// </value>
	public string? IdempotencyKey { get; init; }
}
