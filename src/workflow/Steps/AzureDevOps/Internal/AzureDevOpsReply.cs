// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>Names one call of a step, for the connection it goes through and for what a failure says.</summary>
/// <param name="Step">The name of the step without a service key.</param>
/// <param name="Connection">The name of the connection.</param>
/// <param name="StepName">The name the step runs under, which the connection is checked against, or <see langword="null"/>.</param>
internal readonly record struct AzureDevOpsCall(string Step, string Connection, string? StepName);

/// <summary>What Azure DevOps answered to a call that it accepted.</summary>
/// <typeparam name="T">The type of the body.</typeparam>
/// <param name="Body">The body as Azure DevOps sent it. Its strings go into a result only through <see cref="Text"/>.</param>
/// <param name="Redaction">Takes the secrets of the connection out of what Azure DevOps sent.</param>
/// <param name="Truncated">Whether a list was cut before its last item.</param>
/// <param name="BaseAddress">The address of the organization, or <see langword="null"/> for a list.</param>
internal sealed record AzureDevOpsReply<T>(T Body, IConnectionRedaction Redaction, bool Truncated = false, Uri? BaseAddress = null)
{
	/// <summary>Makes a string of the body fit for a result: the secrets of the connection are taken out and it is cut.</summary>
	/// <param name="value">The string, or <see langword="null"/>.</param>
	/// <param name="maxLength">The most UTF-16 characters to keep.</param>
	/// <returns>The string, or <see langword="null"/> when there is none or it is empty.</returns>
	public string? Text(string? value, int maxLength = AzureDevOpsLimits.MAX_TEXT_LENGTH)
		// Redacted before it is cut, so that half a secret does not survive
		=> string.IsNullOrEmpty(value) ? null : AzureDevOpsText.Cut(Redaction.Redact(value), maxLength);
}
