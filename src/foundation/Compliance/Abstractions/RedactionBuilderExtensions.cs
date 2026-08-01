// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// Registers the GoldBull masking redactors with an <see cref="IRedactionBuilder"/>.
/// </summary>
/// <example>
/// <code>
/// services.AddRedaction(builder => builder.AddRedactors());
/// </code>
/// </example>
public static class RedactionBuilderExtensions
{
	/// <summary>
	/// Maps the <see cref="Taxonomy"/> to the masking redactors: <see cref="EmailMaskRedactor"/> for email addresses and
	/// <see cref="TailMaskRedactor"/> for phone numbers, identifiers and webhook URLs.
	/// </summary>
	/// <param name="builder">The redaction builder, usually the one <c>AddRedaction</c> passes to its callback.</param>
	/// <returns>The same <paramref name="builder"/>, to chain further registrations.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The fallback redactor is left to the application: a classification outside the GoldBull taxonomy keeps whatever
	/// <c>SetFallbackRedactor</c> chose, which erases the value when nothing was chosen.
	/// </remarks>
	public static IRedactionBuilder AddRedactors(this IRedactionBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = builder.SetRedactor<TailMaskRedactor>(Taxonomy.PhoneNumber);
		_ = builder.SetRedactor<IdentifierMaskRedactor>(Taxonomy.Identifier);
		_ = builder.SetRedactor<EraseRedactor>(Taxonomy.WebhookUrl);
		_ = builder.SetRedactor<EmailMaskRedactor>(Taxonomy.EmailAddress);

		return builder;
	}
}
