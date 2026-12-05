// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Logging.Testing;

/// <summary>
/// Sets the ambient culture and the process-wide log culture for a test and restores both when disposed.
/// </summary>
/// <remarks>
/// <see cref="LogCulture.Current"/> is shared by the whole process, so the tests that use this type belong to a collection named
/// <see cref="COLLECTION_NAME"/> that does not run in parallel. Each test assembly defines that collection.
/// </remarks>
public sealed class CultureScope : IDisposable
{
	/// <summary>
	/// The name of the collection of the tests that change a culture.
	/// </summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
	public const string COLLECTION_NAME = "LogCulture";

	private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
	private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;
	private readonly CultureInfo? _logCulture = LogCulture.Current;

	/// <summary>
	/// Initializes a new instance of the <see cref="CultureScope"/> class.
	/// </summary>
	/// <param name="culture">The culture that formats values, or <see langword="null"/> to keep the current one.</param>
	/// <param name="uiCulture">The culture that selects templates, or <see langword="null"/> to keep the current one.</param>
	/// <param name="logCulture">The process-wide log culture, or <see langword="null"/> for none.</param>
	public CultureScope(string? culture = null, string? uiCulture = null, string? logCulture = null)
	{
		if (culture is not null)
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
		}

		if (uiCulture is not null)
		{
			CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(uiCulture);
		}

		LogCulture.Current = logCulture is null ? null : CultureInfo.GetCultureInfo(logCulture);
	}

	/// <inheritdoc />
	public void Dispose()
	{
		CultureInfo.CurrentCulture = _culture;
		CultureInfo.CurrentUICulture = _uiCulture;
		LogCulture.Current = _logCulture;
	}
}
