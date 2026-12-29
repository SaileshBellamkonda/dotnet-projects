// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Names one call of a step, for the connection it goes through and for what a failure says.</summary>
/// <param name="Step">The name of the step without a service key.</param>
/// <param name="Connection">The name of the connection.</param>
/// <param name="StepName">The name the step runs under, which the connection is checked against, or <see langword="null"/>.</param>
internal readonly record struct JiraCall(string Step, string Connection, string? StepName);

/// <summary>What Jira answered to a call that it accepted.</summary>
/// <typeparam name="T">The type of the body.</typeparam>
/// <param name="Body">The body as Jira sent it. Its strings go into a result only through <see cref="Text"/>.</param>
/// <param name="Redaction">Takes the secrets of the connection out of what Jira sent.</param>
/// <param name="BaseAddress">The base address of the connection.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed record JiraReply<T>(T Body, IConnectionRedaction Redaction, Uri BaseAddress)
{
	// Where a token with scopes goes, which says nothing about the address of the site
	private const string GATEWAY_HOST = "api.atlassian.com";

	/// <summary>Makes a string of the body fit for a result: the secrets of the connection are taken out and it is cut.</summary>
	/// <param name="value">The string, or <see langword="null"/>.</param>
	/// <param name="maxLength">The most UTF-16 characters to keep.</param>
	/// <returns>The string, or <see langword="null"/> when there is none or it is empty.</returns>
	public string? Text(string? value, int maxLength = JiraLimits.MAX_TEXT_LENGTH)
		// Redacted before it is cut, so that half a secret does not survive
		=> string.IsNullOrEmpty(value) ? null : JiraText.Cut(Redaction.Redact(value), maxLength);

	/// <summary>Writes the address of an issue in the browser.</summary>
	/// <param name="issueKey">The key of the issue, as <see cref="Text"/> gave it.</param>
	/// <returns>The address, or <see langword="null"/> when the connection goes through the gateway, which does not say where the site is.</returns>
	public string? BrowseUrl(string issueKey)
		=> BaseAddress.Host.Equals(GATEWAY_HOST, StringComparison.OrdinalIgnoreCase)
			? null
			: Redaction.Redact($"{BaseAddress.AbsoluteUri.TrimEnd('/')}/browse/{Uri.EscapeDataString(issueKey)}");
}
