// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// The configuration value that selects the <see cref="UiRenderMode"/> of an application.
/// </summary>
/// <remarks>
/// <para>
/// The server half of a host reads it to enable the render mode and a shell reads it to render its pages with it, so
/// both read the same value in the same way.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class UiRenderModeSetting
{
	/// <summary>The configuration key.</summary>
	public const string KEY = "Ui:RenderMode";

	/// <summary>
	/// Reads a configured render mode.
	/// </summary>
	/// <param name="value">The configured value, or <see langword="null"/> when there is none.</param>
	/// <returns><see cref="UiRenderMode.Server"/> without a value, otherwise the named render mode, ignoring case.</returns>
	/// <exception cref="InvalidOperationException"><paramref name="value"/> names no render mode.</exception>
	public static UiRenderMode Parse(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return UiRenderMode.Server;
		}

		// By name only: Enum.Parse would also accept a number.
		foreach (UiRenderMode mode in Enum.GetValues<UiRenderMode>())
		{
			if (string.Equals(value.Trim(), mode.ToString(), StringComparison.OrdinalIgnoreCase))
			{
				return mode;
			}
		}

		throw new InvalidOperationException($"{KEY} is '{value}'. Use {nameof(UiRenderMode.Server)} or {nameof(UiRenderMode.WebAssembly)}.");
	}
}
