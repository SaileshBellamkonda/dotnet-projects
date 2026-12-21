// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>
/// One configured API key and the scopes it grants.
/// </summary>
/// <remarks>
/// Settable properties, not <c>init</c> — see <see cref="WorkflowApiOptions"/>'s remarks on why the configuration
/// binder silently leaves an <c>init</c>-only property at its default instead of binding it.
/// </remarks>
public sealed class WorkflowApiKeyOptions
{
	/// <summary>Gets the key value a caller must present in the <c>X-API-Key</c> header.</summary>
	public string Key { get; set; } = string.Empty;

	/// <summary>
	/// Gets the scopes this key grants, as one space-delimited string — the same shape
	/// <c>ScopeRequirement</c> already expects from a JWT's <c>scope</c> claim.
	/// </summary>
	public string Scopes { get; set; } = string.Empty;

	/// <summary>
	/// Gets the task hubs this key authorizes. Empty (the default) authorizes every hub — today's behavior,
	/// unchanged for a deployment that never sets this.
	/// </summary>
	public IReadOnlyList<string> HubNames { get; set; } = [];

	/// <summary>
	/// Gets the workflow name patterns this key is limited to, or <see langword="null"/> (the default) for a key that sees
	/// every name, as before this setting existed.
	/// </summary>
	/// <remarks>
	/// Read as <see cref="WorkflowNamePatterns"/> describes. A blank entry stops the host at start-up.
	/// <para>
	/// <strong>Configuration cannot write an empty list.</strong> The configuration binder leaves the property <see langword="null"/>
	/// for an empty list, for a scalar string and for a misspelled property name, and each of those is a key that sees every name.
	/// A key that must see no name is simply not configured. Only code can set an empty list, which sees no name.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string>? WorkflowNames { get; set; }

	/// <summary>Reports whether this key authorizes the given task hub.</summary>
	/// <param name="taskHub">The task hub the caller is targeting.</param>
	/// <returns><see langword="true"/> when <see cref="HubNames"/> is empty, or contains <paramref name="taskHub"/>.</returns>
	public bool AuthorizesHub(string taskHub)
		=> HubNames.Count == 0 || HubNames.Contains(taskHub, StringComparer.Ordinal);
}
