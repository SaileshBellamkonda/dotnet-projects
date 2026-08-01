// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// Extension methods that redact a value through an <see cref="IRedactorProvider"/> in one call.
/// </summary>
public static class RedactorProviderExtensions
{
	/// <summary>
	/// Redacts a string with the redactor the provider holds for a classification.
	/// </summary>
	/// <param name="provider">The provider that supplies the redactor.</param>
	/// <param name="classification">The classification of <paramref name="value"/>, usually a member of <see cref="Taxonomy"/>.</param>
	/// <param name="value">The value to redact, or <see langword="null"/>.</param>
	/// <returns>The redacted value, or <see langword="null"/> when <paramref name="value"/> is <see langword="null"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="provider"/> is <see langword="null"/>.</exception>
	[return: NotNullIfNotNull(nameof(value))]
	public static string? Redact(this IRedactorProvider provider, DataClassification classification, string? value)
	{
		ArgumentNullException.ThrowIfNull(provider);

		return value is null ? null : provider.GetRedactor(classification).Redact(value);
	}
}
