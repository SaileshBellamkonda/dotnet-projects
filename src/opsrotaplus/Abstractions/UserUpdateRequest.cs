// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a request to update an existing user in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// This record enables partial updates to user entities, allowing modification of only the fields that require changes. All properties are optional except <see cref="Id"/>, which is required to identify the target user. The design supports flexible user management, contract enforcement, and operational efficiency for identity management and synchronization workflows.
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
/// <item>Updating user contact information (email, phone) for notifications</item>
/// <item>Synchronizing user data from external identity providers</item>
/// <item>Managing user lifecycle status (active/inactive) for access control</item>
/// <item>Modifying user metadata for custom attributes and operational workflows</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration:</b> Used in API endpoints, service methods, and synchronization pipelines for user updates. Supports extensibility via <see cref="Metadata"/> and lifecycle management via <see cref="IsActive"/>.
/// </para>
/// <para>
/// <b>Security:</b> Always validate and sanitize <see cref="Metadata"/> to prevent injection issues. Email addresses must be validated for format.
/// </para>
/// <para>
/// A property left <see langword="null"/> is not changed: the update keeps the stored value. To set an optional field back to
/// no value, set its clear flag (<see cref="ClearFullName"/> or <see cref="ClearPhone"/>).
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var updateRequest = new UserUpdateRequest
/// {
///     Id = userId,
///     Email = &quot;newemail@example.com&quot;,
///     Phone = &quot;+1234567890&quot;,
///     IsActive = true
/// };
/// </code>
/// </example>
/// <seealso cref="Guid"/>
/// <seealso cref="JsonNode"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
public sealed record UserUpdateRequest
{
	/// <summary>
	/// Gets the unique identifier of the user to be updated.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the user's unique identifier.
	/// </value>
	/// <remarks>
	/// Required. Used as the primary key for update operations.
	/// </remarks>
	public required Guid Id { get; init; }

	/// <summary>
	/// Gets the external user identifier from an identity provider system.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the external user identifier, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for synchronization with external identity providers such as Azure Active Directory or LDAP.
	/// </remarks>
	public string? UserId { get; init; }

	/// <summary>
	/// Gets the full name of the user.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the user's full name, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for display purposes in UI, notifications, and reports.
	/// </remarks>
	public string? FullName { get; init; }

	/// <summary>
	/// Gets a value indicating whether the update removes the full name.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to set the stored full name to no value; otherwise, <see langword="false"/>. The default is <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// The flag wins over a <see langword="null"/> <see cref="FullName"/>, which on its own keeps the stored value. An update
	/// with both the flag and a value in <see cref="FullName"/> throws an <see cref="ArgumentException"/>.
	/// </remarks>
	public bool ClearFullName { get; init; }

	/// <summary>
	/// Gets the email address of the user.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing a valid email address, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Must be a valid email format when provided. Used for notifications, authentication, and contact purposes.
	/// </remarks>
	public string? Email { get; init; }

	/// <summary>
	/// Gets the phone number of the user.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the user's phone number in E.164 format, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Should follow E.164 international format when provided. Used for SMS notifications and voice calls.
	/// </remarks>
	public string? Phone { get; init; }

	/// <summary>
	/// Gets a value indicating whether the update removes the phone number.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to set the stored phone number to no value; otherwise, <see langword="false"/>. The default is <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// The flag wins over a <see langword="null"/> <see cref="Phone"/>, which on its own keeps the stored value. An update
	/// with both the flag and a value in <see cref="Phone"/> throws an <see cref="ArgumentException"/>.
	/// </remarks>
	public bool ClearPhone { get; init; }

	/// <summary>
	/// Gets arbitrary metadata associated with the user.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Can include user preferences, custom attributes, or integration data. Always validate and sanitize to prevent injection issues.
	/// </remarks>
	public JsonNode? Metadata { get; init; }

	/// <summary>
	/// Gets a value indicating whether the user is active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if active; <see langword="false"/> to deactivate; or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Active users can be assigned to shifts and receive notifications. Inactive users are retained for auditing.
	/// </remarks>
	public bool? IsActive { get; init; }
}
