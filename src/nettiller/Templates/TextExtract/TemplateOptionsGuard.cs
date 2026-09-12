// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Checks engine <see cref="TemplateOptions"/> and <see cref="ExtractOptions"/> where they are passed, instead of where a library is first built or an output is first parsed.
/// </summary>
internal static class TemplateOptionsGuard
{
	/// <summary>Throws when a limit is not positive or the match timeout is outside the range of the engine.</summary>
	/// <param name="options">The options to check.</param>
	/// <exception cref="ArgumentOutOfRangeException">The options are invalid; the exception names the property.</exception>
	/// <remarks>
	/// The engine builds a library lazily in these providers, so an invalid value would otherwise surface at the first command. Reading an empty text validates the options with the ranges of the engine
	/// itself, before it reads anything, so the ranges are not copied here.
	/// </remarks>
	internal static void ThrowIfInvalid(TemplateOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		_ = TextExtractTemplate.Parse(string.Empty, options);
	}

	/// <summary>Throws when the limits of an extraction are missing or one of them is not greater than zero.</summary>
	/// <param name="options">The options to check.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> or its limits are <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A limit is zero or negative; the exception names the property.</exception>
	/// <remarks>
	/// The engine validates the options of an extraction before it reads the input, so extracting an empty text with a template that has no rule validates them with the ranges of the engine itself.
	/// </remarks>
	internal static void ThrowIfInvalid(ExtractOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		_ = TextExtractTemplate.ParseOrThrow("textextract 1\nfield F `x`\nstate Start\n").Extract(string.Empty, options);
	}
}
