// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// An <see cref="IRedactorProvider"/> for the <see cref="Taxonomy"/> that needs no dependency injection.
/// </summary>
/// <remarks>
/// <para>
/// Components that redact take an optional <see cref="IRedactorProvider"/> and fall back to <see cref="Default"/>, so they mask
/// correctly in a process that never configured <c>AddRedaction</c>. An application that configures redaction through
/// <see cref="RedactionBuilderExtensions.AddRedactors"/> (or its own redactors) gets its own provider injected
/// instead.
/// </para>
/// <para>
/// The mapping is fail-closed: a classification this provider does not know is erased completely rather than passed through.
/// A webhook URL is erased as well, because its path or query normally carries the secret token and the end of the URL is where it sits.
/// </para>
/// </remarks>
public sealed class RedactorProvider : IRedactorProvider
{
	private static readonly DataClassificationSet _email = new(Taxonomy.EmailAddress);
	private static readonly DataClassificationSet _phoneNumber = new(Taxonomy.PhoneNumber);
	private static readonly DataClassificationSet _identifier = new(Taxonomy.Identifier);
	private static readonly DataClassificationSet _webhookUrl = new(Taxonomy.WebhookUrl);

	private readonly TailMaskRedactor _tailMask = new();
	private readonly IdentifierMaskRedactor _identifierMask = new();
	private readonly EmailMaskRedactor _emailMask = new();
	private readonly EraseRedactor _erase = new();

	/// <summary>
	/// Gets the shared provider instance.
	/// </summary>
	public static RedactorProvider Default { get; } = new();

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="classifications"/> is <see langword="null"/>.</exception>
	public Redactor GetRedactor(DataClassificationSet classifications)
	{
		ArgumentNullException.ThrowIfNull(classifications);

		if (classifications.Equals(_email))
		{
			return _emailMask;
		}

		if (classifications.Equals(_phoneNumber))
		{
			return _tailMask;
		}

		if (classifications.Equals(_identifier))
		{
			return _identifierMask;
		}

		if (classifications.Equals(_webhookUrl))
		{
			return _erase;
		}

		// A webhook URL normally ends in its secret token, so no part of it is kept; neither is anything of an unknown classification
		return _erase;
	}
}
