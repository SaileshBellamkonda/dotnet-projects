// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a user entity in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// Models a user with unique identifiers, contact information, extensible metadata, status, and audit timestamps.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var user = new User
/// {
///     Id = Guid.NewGuid(),
///     UserId = &quot;user@domain.com&quot;,
///     FullName = &quot;John Doe&quot;,
///     Email = &quot;john.doe@example.com&quot;,
///     Phone = &quot;+1234567890&quot;,
///     Metadata = JsonNode.Parse(&quot;&quot;&quot;{&quot;department&quot;: &quot;IT&quot;}&quot;&quot;&quot;),
///     IsActive = true,
///     CreatedAt = DateTime.UtcNow,
///     UpdatedAt = DateTime.UtcNow
/// };
/// </code>
/// </example>
/// <seealso cref="Guid"/>
/// <seealso cref="JsonNode"/>
public sealed record User
{
	/// <summary>
	/// Gets the unique identifier of the user.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the user's unique identifier.
	/// </value>
	/// <remarks>
	/// System-assigned and immutable. Used as the primary key for database and API operations.
	/// </remarks>
	public required Guid Id { get; init; }

	/// <summary>
	/// Gets the external user identifier from an identity provider system.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the external user identifier (e.g., Azure AD object ID, LDAP DN).
	/// </value>
	/// <remarks>
	/// Used for synchronization and integration with external identity providers such as Azure Active Directory or LDAP.
	/// </remarks>
	public required string UserId { get; init; }

	/// <summary>
	/// Gets the full name of the user.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the user's full name, or <see langword="null"/> if not provided.
	/// </value>
	/// <remarks>
	/// Used for display purposes in UI, notifications, and reports. Optional field that may be populated from external identity systems.
	/// </remarks>
	public string? FullName { get; init; }

	/// <summary>
	/// Gets the email address of the user.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing a valid email address.
	/// </value>
	/// <remarks>
	/// Must be a valid email format. Used for notifications, authentication, and contact purposes. Should be unique within the system.
	/// </remarks>
	public required string Email { get; init; }

	/// <summary>
	/// Gets the phone number of the user.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the user's phone number in E.164 format, or <see langword="null"/> if not provided.
	/// </value>
	/// <remarks>
	/// Optional field used for SMS notifications, voice calls, and emergency contact. Should follow E.164 international format when provided.
	/// </remarks>
	public string? Phone { get; init; }

	/// <summary>
	/// Gets arbitrary metadata associated with the user.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata such as preferences, custom attributes, or integration data.
	/// </value>
	/// <remarks>
	/// Can include user preferences, department information, location details, or other custom properties. Always validate and sanitize to prevent injection issues.
	/// </remarks>
	public required JsonNode Metadata { get; init; }

	/// <summary>
	/// Gets a value indicating whether the user is active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if the user is active; otherwise, <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// Active users can be assigned to shifts and receive notifications. Inactive users are retained for auditing but excluded from operational workflows.
	/// </remarks>
	public required bool IsActive { get; init; }

	/// <summary>
	/// Gets the timestamp when the user was created.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the creation timestamp in UTC.
	/// </value>
	/// <remarks>
	/// Set when the user is first created in the system. Used for compliance and reporting.
	/// </remarks>
	public required DateTime CreatedAt { get; init; }

	/// <summary>
	/// Gets the timestamp when the user was last updated.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the last update timestamp in UTC.
	/// </value>
	/// <remarks>
	/// Updated whenever user details or metadata changes. Used for auditing, change tracking, and concurrency control.
	/// </remarks>
	public required DateTime UpdatedAt { get; init; }
}
