// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Host-written text with its e-mail addresses and phone numbers masked, for step inputs that are recorded in workflow
/// history.
/// </summary>
/// <remarks>
/// <para>
/// The text is masked when the value is built, so before the engine serializes a step input, and again when it is read
/// from JSON. In JSON the value is a plain string. Masking a masked text changes nothing.
/// </para>
/// <para>
/// An e-mail address becomes <c>[email]</c>. A phone number becomes <c>[phone]</c>: a <c>+</c> followed by 8 to 15
/// digits, optionally separated by spaces, dots, dashes or parentheses, or a group of 3, 3 and 4 digits with separators.
/// A <c>+</c> followed by a longer run that has separators is masked whole.
/// </para>
/// <para>
/// Not masked: digit runs without a <c>+</c> or separators, identifiers, IP addresses, timestamps, names, URLs and
/// anything else the patterns miss, for example a national number grouped in another way, or an address written as
/// <c>name at host</c> or with a quoted local part. A value passed to a step as a plain string or plain JSON (a step
/// called by name, or from a workflow definition) is recorded as given, as are the host's own workflow input, events,
/// status and outputs. A host serializer that ignores <see cref="JsonConverterAttribute"/> does not use this type's JSON
/// form.
/// </para>
/// <para>The patterns are part of version 1 of the step contracts.</para>
/// </remarks>
[JsonConverter(typeof(MaskedTextJsonConverter))]
public sealed record MaskedText
{
	/// <summary>The most characters a text may have, before and after masking.</summary>
	public const int MaxLength = 65_536;

	/// <summary>Initializes a new instance of the <see cref="MaskedText"/> class, masking <paramref name="value"/>.</summary>
	/// <param name="value">The text to mask.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when the text is longer than <see cref="MaxLength"/>, before or after masking. The message does not quote
	/// the text.
	/// </exception>
	public MaskedText(string value)
	{
		ArgumentNullException.ThrowIfNull(value);
		Value = TextMasker.Mask(value);
	}

	/// <summary>Gets the masked text.</summary>
	/// <value>The masked text.</value>
	public string Value { get; }

	/// <summary>Masks a text.</summary>
	/// <param name="value">The text to mask.</param>
	/// <returns>The masked text, or <see langword="null"/> when <paramref name="value"/> is <see langword="null"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when the text is longer than <see cref="MaxLength"/>.</exception>
	[return: NotNullIfNotNull(nameof(value))]
	public static implicit operator MaskedText?(string? value) => value is null ? null : new MaskedText(value);

	/// <summary>Masks a text; the named form of the conversion from <see cref="string"/>.</summary>
	/// <param name="value">The text to mask.</param>
	/// <returns>The masked text, or <see langword="null"/> when <paramref name="value"/> is <see langword="null"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when the text is longer than <see cref="MaxLength"/>.</exception>
	[return: NotNullIfNotNull(nameof(value))]
	public static MaskedText? FromString(string? value) => value;

	/// <inheritdoc/>
	public override string ToString() => Value;
}
