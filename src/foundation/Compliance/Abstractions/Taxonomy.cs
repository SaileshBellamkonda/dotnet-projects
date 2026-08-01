// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// The GoldBull data-classification taxonomy: the kinds of sensitive text the solution masks before it reaches logs.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="DataClassification"/> names a kind of data, not how to protect it; the redactor registered for the
/// classification decides that. <see cref="RedactorProvider"/> and
/// <see cref="RedactionBuilderExtensions.AddRedactors"/> map these values to the masking redactors, and an
/// application can map them differently (for example to a keyed hash) without touching the code that logs the values.
/// </para>
/// <para>
/// Use the matching attributes (<see cref="PhoneNumberDataAttribute"/>, <see cref="EmailAddressDataAttribute"/>,
/// <see cref="IdentifierDataAttribute"/>, <see cref="WebhookUrlDataAttribute"/>) to classify a parameter of a
/// <c>[LocalizedLoggerMessage]</c> method, or pass a value from this class to
/// <see cref="RedactorProviderExtensions.Redact"/> to redact explicitly.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required by the repository's constant naming convention.")]
public static class Taxonomy
{
	/// <summary>
	/// The name of the taxonomy, shared by every classification below.
	/// </summary>
	public const string NAME = "GoldBull";

	/// <summary>
	/// A phone number in any notation, for example an E.164 number.
	/// </summary>
	public static DataClassification PhoneNumber { get; } = new(NAME, nameof(PhoneNumber));

	/// <summary>
	/// An email address.
	/// </summary>
	public static DataClassification EmailAddress { get; } = new(NAME, nameof(EmailAddress));

	/// <summary>
	/// An identifier that can single out a person or a conversation, such as a chat channel, user or push-recipient id.
	/// </summary>
	public static DataClassification Identifier { get; } = new(NAME, nameof(Identifier));

	/// <summary>
	/// A webhook URL, whose path or query usually carries a secret token.
	/// </summary>
	public static DataClassification WebhookUrl { get; } = new(NAME, nameof(WebhookUrl));
}
