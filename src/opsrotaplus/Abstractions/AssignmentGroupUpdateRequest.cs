// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents an OpsRotaPlus assignment group update request.
/// Enables robust assignment group management by allowing partial updates to group properties.
/// </summary>
/// <remarks>
/// This record encapsulates the data required to update an existing assignment group in the OpsRotaPlus system.
/// All properties are optional except <see cref="Id"/>, enabling partial updates for flexible group management.
/// <para>
/// A property left <see langword="null"/> is not changed: the update keeps the stored value. To set an optional field back to
/// no value, set its clear flag (<see cref="ClearDescription"/>).
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var updateRequest = new AssignmentGroupUpdateRequest
/// {
///     Id = groupId,
///     GroupName = &quot;Ops Team&quot;,
///     Description = &quot;Updated description&quot;
/// };
/// // Use with UpdateAssignmentGroupAsync for partial updates
/// </code>
/// </example>
/// <seealso cref="AssignmentGroupUpdateRequest"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
public sealed record AssignmentGroupUpdateRequest
{
	/// <summary>
	/// Gets the unique identifier for the assignment group to update.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the group's unique identifier.
	/// </value>
	/// <remarks>
	/// Required. Used for precise group lookup in update operations.
	/// </remarks>
	public required Guid Id { get; init; }

	/// <summary>
	/// Gets the external group identifier for cross-system resolution.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the external identifier, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Enables integration with external identity providers.
	/// </remarks>
	public string? GroupId { get; init; }

	/// <summary>
	/// Gets the human-readable group name.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the group name, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for display and lookup.
	/// </remarks>
	public string? GroupName { get; init; }

	/// <summary>
	/// Gets the group description.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the description, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for documentation and context.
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
	/// Gets arbitrary metadata associated with the group.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Enables extensibility for custom attributes.
	/// </remarks>
	public JsonNode? Metadata { get; init; }

	/// <summary>
	/// Gets a value indicating whether the group is active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if active; <see langword="false"/> to deactivate; or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Enables lifecycle management.
	/// </remarks>
	public bool? IsActive { get; init; }

	/// <summary>
	/// Gets the last round robin index used for assignments.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> representing the index, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for fair assignment distribution.
	/// </remarks>
	public int? LastRrIndex { get; init; }
}
