// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>
/// Configures one task hub this API serves.
/// </summary>
public sealed class TaskHubOptions
{
	/// <summary>Gets the PostgreSQL connection string for this hub's store.</summary>
	/// <remarks>
	/// <strong>Not <c>required</c>, which is a deviation from the repo's DTO convention and a deliberate one.</strong>
	/// The configuration binder source generator cannot satisfy a <c>required</c> member — it constructs and then
	/// assigns — so marking it would fail the build (CS9035) rather than enforce anything. A missing value is
	/// therefore caught at startup instead, where the message can name the offending hub.
	/// </remarks>
	public string ConnectionString { get; set; } = string.Empty;

	/// <summary>Gets the hub name recorded in storage, when it differs from the route segment.</summary>
	/// <remarks>
	/// Defaults to the route segment. Kept separate because the route segment is a public API identifier that must
	/// stay stable for generated clients, while the stored hub name is an operational detail that a deployment may
	/// need to change — renaming one should not force renaming the other.
	/// </remarks>
	public string? HubName { get; set; }

	/// <summary>Gets how long this hub's claimed work items stay leased before becoming reclaimable.</summary>
	/// <remarks>
	/// <see langword="null"/> (the default) leaves the storage provider's own default in place — e.g.
	/// <c>PostgreSqlWorkflowStoreOptions.LeaseDuration</c>'s two minutes. Different hubs can carry very different
	/// processing-time profiles, so this is per-hub rather than a single host-wide setting.
	/// </remarks>
	public TimeSpan? LeaseDuration { get; set; }
}
