// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a request to update a group.
/// </summary>
/// <remarks>
/// <para>
/// This record encapsulates the data required to update an existing group in the OpsRotaPlus system. All properties except <see cref="Id"/> are optional, enabling partial updates for flexible group management, contract enforcement, and operational efficiency. Validation is enforced in the contracts layer for data integrity.
/// </para>
/// <para>
/// <b>Usage scenarios:</b>
/// <list type="bullet">
///   <item>Updating group names, descriptions, or metadata for operational clarity</item>
///   <item>Managing group lifecycle status (active/inactive) for access control and reporting</item>
///   <item>Synchronizing external system references and metadata</item>
///   <item>Applying custom attributes or configuration for extensibility</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration notes:</b> Used in API endpoints, service methods, and onboarding pipelines for group updates. Supports extensibility via <see cref="Metadata"/> and lifecycle management via <see cref="IsActive"/>.
/// </para>
/// <para>
/// <b>Extensibility &amp; Security:</b> The <see cref="Metadata"/> property allows for custom attributes and configuration. Always validate and sanitize metadata to prevent injection or data integrity issues. Use <see cref="IsActive"/> for lifecycle management and access control.
/// </para>
/// <para>
/// A property left <see langword="null"/> is not changed: the update keeps the stored value. To set an optional field back to
/// no value, set its clear flag (<see cref="ClearDescription"/>).
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var updateRequest = new GroupUpdateRequest
/// {
///     Id = groupId,
///     Name = &quot;Ops Team&quot;,
///     Description = &quot;Operations group&quot;,
///     Metadata = JsonNode.Parse(&quot;&quot;&quot;{ &quot;region&quot;: &quot;EMEA&quot; }&quot;&quot;&quot;),
///     IsActive = true
/// };
/// </code>
/// </example>
/// <seealso cref="Guid"/>
/// <seealso cref="JsonNode"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
public sealed record GroupUpdateRequest
{
	/// <summary>
	/// Gets the unique identifier for the group to update.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the group's unique identifier.
	/// </value>
	/// <remarks>
	/// Required. Used as the primary key for update operations.
	/// </remarks>
	public required Guid Id { get; init; }

	/// <summary>
	/// Gets the new group name.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the group name, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Group names are expected to be unique within the system.
	/// </remarks>
	public string? Name { get; init; }

	/// <summary>
	/// Gets the new group description.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the description, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for UI display, reporting, and documentation.
	/// </remarks>
	public string? Description { get; init; }

	/// <summary>
	/// Gets a value indicating whether the update removes the description.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to set the stored description to no value; otherwise, <see langword="false"/>. The default is <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// The flag wins over a <see langword="null"/> <see cref="Description"/>, which on its own keeps the stored value. An update
	/// with both the flag and a value in <see cref="Description"/> throws an <see cref="ArgumentException"/>.
	/// </remarks>
	public bool ClearDescription { get; init; }

	/// <summary>
	/// Gets arbitrary group metadata.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Can include region, priority, tags, or custom properties. Always validate and sanitize to prevent injection issues.
	/// </remarks>
	public JsonNode? Metadata { get; init; }

	/// <summary>
	/// Gets a value indicating whether the group is active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if active; <see langword="false"/> to deactivate; or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Active groups are available for membership; inactive groups are retained for auditing.
	/// </remarks>
	public bool? IsActive { get; init; }
}
