// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>What a connector store accepts.</summary>
/// <remarks>Shared by every <see cref="IWorkflowConnectorPublishingStore"/>, so that all of them draw the line in the same place.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
public static class WorkflowConnectorLimits
{
	/// <summary>The most characters the name of a connector has.</summary>
	public const int MAX_NAME_LENGTH = 64;

	/// <summary>The most UTF-8 bytes one document has.</summary>
	public const int MAX_DOCUMENT_BYTES = 1024 * 1024;

	/// <summary>The most versions, of all connectors and in any status, one task hub holds.</summary>
	public const int MAX_VERSIONS_PER_HUB = 500;

	/// <summary>The most bytes of a description that the importer takes.</summary>
	public const int MAX_IMPORT_BYTES = 10 * 1024 * 1024;

	// Throws on a lone surrogate, which the default encoding would replace.
	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Says what is wrong with a publication.</summary>
	/// <param name="publication">The publication as received.</param>
	/// <returns>What is wrong, or <see langword="null"/> when the store can be asked to keep it. The text repeats nothing of the publication.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="publication"/> is <see langword="null"/>.</exception>
	public static string? Validate(WorkflowConnectorPublication publication)
	{
		ArgumentNullException.ThrowIfNull(publication);

		if (!IsValidName(publication.Name))
		{
			return $"A connector name needs from 1 to {MAX_NAME_LENGTH} ASCII letters, digits, '-' and '_'.";
		}

		if (publication.Version < 1)
		{
			return "A connector version is a number from 1.";
		}

		if (publication.StepCount < 0 || publication.SchemaBytes < 0)
		{
			return "A step count and schema bytes are not negative.";
		}

		return ValidateDocument(publication.Document);
	}

	/// <summary>Says whether a text can be the name of a connector.</summary>
	/// <param name="name">The name.</param>
	/// <returns>
	/// <see langword="true"/> for 1 to <see cref="MAX_NAME_LENGTH"/> ASCII letters, digits, <c>-</c> and <c>_</c>.
	/// </returns>
	public static bool IsValidName([NotNullWhen(true)] string? name)
		=> name is { Length: > 0 and <= MAX_NAME_LENGTH }
			&& name.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

	private static string? ValidateDocument(string? document)
	{
		if (string.IsNullOrEmpty(document))
		{
			return "A connector needs a document.";
		}

		string tooLarge = $"A connector document takes at most {MAX_DOCUMENT_BYTES} UTF-8 bytes.";

		// Every character takes at least one byte, so a longer text is refused without being encoded.
		if (document.Length > MAX_DOCUMENT_BYTES)
		{
			return tooLarge;
		}

		// A database keeps no zero character in a text.
		if (document.Contains('\0', StringComparison.Ordinal))
		{
			return "A connector document holds no zero character.";
		}

		try
		{
			return _strictUtf8.GetByteCount(document) > MAX_DOCUMENT_BYTES ? tooLarge : null;
		}
		catch (EncoderFallbackException)
		{
			return "A connector document is well formed Unicode text.";
		}
	}
}
