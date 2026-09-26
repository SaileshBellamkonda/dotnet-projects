// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Checks the arguments of the two importers before any work is done.
/// </summary>
internal static class LegacyImportGuard
{
	/// <summary>
	/// Validates the options of a conversion.
	/// </summary>
	/// <param name="options">The options; already known not to be <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">
	/// Thrown, naming the property, when <c>Limits</c> or <c>CatalogLimits</c> is <see langword="null"/>, or when the notice is
	/// wanted and <c>SourcePath</c> or <c>UpstreamTag</c> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown, naming the property, when a limit or the timeout is out of range.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown, naming the property, when the notice is wanted and <c>SourcePath</c> or <c>UpstreamTag</c> is not null but empty, has
	/// leading or trailing blanks or contains a control character.
	/// </exception>
	/// <remarks>
	/// Both groups of limits are validated by both importers, because the options are one object and the specification does
	/// not tell the two uses apart.
	/// </remarks>
	internal static void Validate(ImportOptions options)
	{
		ArgumentNullException.ThrowIfNull(options.Limits, nameof(ImportOptions.Limits));
		ArgumentNullException.ThrowIfNull(options.CatalogLimits, nameof(ImportOptions.CatalogLimits));

		options.Limits.Validate();
		options.CatalogLimits.Validate();

		if (options.IncludeNotice)
		{
			ValidateNoticeText(options.SourcePath, nameof(ImportOptions.SourcePath));
			ValidateNoticeText(options.UpstreamTag, nameof(ImportOptions.UpstreamTag));
		}
	}

	private static void ValidateNoticeText(string? value, string propertyName)
	{
		ArgumentNullException.ThrowIfNull(value, propertyName);

		if (value.Length == 0 || value[0] == ' ' || value[^1] == ' ' || ContainsControlCharacter(value))
		{
			throw new ArgumentException(
				"The value is written into a comment line: it must not be empty, have leading or trailing blanks or contain a control character.",
				propertyName);
		}
	}

	private static bool ContainsControlCharacter(string value)
	{
		foreach (char c in value)
		{
			if (char.IsControl(c))
			{
				return true;
			}
		}

		return false;
	}
}
