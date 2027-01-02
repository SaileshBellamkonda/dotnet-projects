// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>The input of <c>PowerShell/Invoke</c>.</summary>
/// <param name="Script">The name of a script in <see cref="PowerShellStepOptions.Scripts"/>. It is not a path.</param>
/// <param name="Parameters">
/// Values for declared parameters of the script, or <see langword="null"/> for none. The workflow history keeps them, so they must hold no secret. A
/// parameter that the options mark as secret cannot be passed.
/// </param>
/// <param name="Target">
/// The name of a connection of type <c>pssh</c> or <c>winrm</c> that the script allows, or <see langword="null"/> to run on the worker.
/// </param>
public sealed record PowerShellInvokeRequestV1(
	string Script,
	IReadOnlyDictionary<string, JsonElement>? Parameters = null,
	[property: ConnectionName] string? Target = null) : BaseInput
{
	/// <summary>Gets a value indicating whether the output and the errors are left out of the result.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool OmitOutput { get; init; }

	/// <summary>Gets the key by which a script can recognize a repeated run.</summary>
	/// <value>
	/// Set as <c>$env:GB_IDEMPOTENCY_KEY</c> where the script runs, or <see langword="null"/> for none. A blank key and a control character are refused.
	/// </value>
	public string? IdempotencyKey { get; init; }

	/// <summary>Gets how long the run may take, the connect included.</summary>
	/// <value><see langword="null"/> for the configured default. More than <see cref="PowerShellStepOptions.MaxTimeout"/> is refused.</value>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets a value indicating whether an exit code other than zero, or an error of the script, fails the step.</summary>
	/// <value><see langword="true"/> by default. Text that a native program writes to its error stream is no error of the script.</value>
	public bool FailOnError { get; init; } = true;
}
