// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a request to create a new user in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// This record defines the schema for user creation requests in the OpsRotaPlus platform, supporting robust onboarding, identity management, and extensibility for future requirements.
/// </para>
/// <para>
/// Key features:
/// <list type="bullet">
///   <item>Strict validation of required fields such as <see cref="UserId"/> and <see cref="Email"/> for data integrity.</item>
///   <item>Support for optional fields like <see cref="FullName"/>, <see cref="Phone"/>, and extensible <see cref="Metadata"/> for custom attributes.</item>
///   <item>Designed for integration with external identity providers (e.g., Azure AD) and downstream systems.</item>
///   <item>Enables lifecycle management via the <see cref="IsActive"/> property.</item>
///   <item>All properties are immutable after creation to ensure consistency and auditability.</item>
/// </list>
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="bullet">
///   <item>Onboarding new users from external identity sources.</item>
///   <item>Automated user provisioning via API integrations.</item>
///   <item>Bulk import of users with custom metadata for department, role, or permissions.</item>
/// </list>
/// </para>
/// <para>
/// Security and validation:
/// <list type="bullet">
///   <item>All identifiers must be unique and non-empty.</item>
///   <item>Email addresses are validated for format and required for communication.</item>
///   <item>Metadata must be a valid JSON object; use for extensible, non-breaking schema evolution.</item>
///   <item>Phone numbers are optional but recommended for notification workflows.</item>
/// </list>
/// </para>
/// <para>
/// Integration notes:
/// <list type="bullet">
///   <item>Intended for use with RESTful APIs, message brokers, or direct service calls.</item>
///   <item>Compatible with JSON serialization and contract versioning strategies.</item>
///   <item>Ensure all required fields are populated to avoid validation errors.</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var request = new UserCreateRequest
/// {
///     UserId = &quot;aad-object-id&quot;,
///     FullName = &quot;Jane Doe&quot;,
///     Email = &quot;jane.doe@example.com&quot;,
///     Phone = &quot;+1234567890&quot;,
///     Metadata = JsonNode.Parse(&quot;&quot;&quot;{ &quot;department&quot;: &quot;IT&quot;, &quot;role&quot;: &quot;admin&quot; }&quot;&quot;&quot;),
///     IsActive = true
/// };
/// </code>
/// </example>
/// <seealso cref="JsonNode"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.text.json.nodes.jsonnode">JsonNode Documentation</seealso>
public sealed record UserCreateRequest
{
	/// <summary>
	/// Gets the external user identifier for cross-system identity resolution.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the external user identifier (typically an Azure AD object ID). Cannot be empty.
	/// </value>
	/// <remarks>
	/// Required for robust user lookup and onboarding.
	/// </remarks>
	[StringLength(63, MinimumLength = 1, ErrorMessage = "UserId cannot be empty.")]
	public required string UserId { get; init; }

	/// <summary>
	/// Gets the full name of the user.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the user's full name, or <see langword="null"/> if not provided.
	/// </value>
	/// <remarks>
	/// Enables clear identification and display in user interfaces.
	/// </remarks>
	public string? FullName { get; init; }

	/// <summary>
	/// Gets the email address of the user.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing a valid email address.
	/// </value>
	/// <remarks>
	/// Required for communication and identity verification. Must be a valid email address format.
	/// </remarks>
	[EmailAddress(ErrorMessage = "Invalid email address format.")]
	public required string Email { get; init; }

	/// <summary>
	/// Gets the phone number of the user.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the user's phone number, or <see langword="null"/> if not provided.
	/// </value>
	/// <remarks>
	/// Optional. Enables contact and notification capabilities.
	/// </remarks>
	public string? Phone { get; init; }

	/// <summary>
	/// Gets or sets additional metadata about the user in JSON format.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing user metadata. Defaults to an empty <see cref="JsonObject"/>.
	/// </value>
	/// <remarks>
	/// Enables extensibility for custom attributes and integration scenarios. Must be a valid JSON object.
	/// </remarks>
	public JsonNode Metadata { get; init; } = new JsonObject();

	/// <summary>
	/// Gets or sets a value indicating whether the user is active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if the user is active; otherwise, <see langword="false"/>. Defaults to <see langword="true"/>.
	/// </value>
	/// <remarks>
	/// Enables robust user lifecycle management.
	/// </remarks>
	public bool IsActive { get; init; } = true;
}
