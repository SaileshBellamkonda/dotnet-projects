// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;

namespace GoldBull.Ui.Components;

/// <summary>
/// One named value of a <see cref="KeyValueGrid"/>.
/// </summary>
public sealed record KeyValueItem
{
	/// <summary>
	/// Describes a named value.
	/// </summary>
	/// <param name="label">The name of the value.</param>
	/// <param name="value">The value as text, or <see langword="null"/> when there is none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="label"/> is empty or white space.</exception>
	public KeyValueItem(string label, string? value = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(label);

		Label = label;
		Value = value;
	}

	/// <summary>
	/// Gets the name of the value.
	/// </summary>
	/// <value>A non-empty <see langword="string"/>.</value>
	public string Label { get; }

	/// <summary>
	/// Gets the value as text.
	/// </summary>
	/// <value>The text, or <see langword="null"/> when there is none.</value>
	public string? Value { get; }

	/// <summary>
	/// Gets whether the value is machine text, such as an identifier, and is shown in the fixed-width font.
	/// </summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Monospace { get; init; }

	/// <summary>
	/// Gets whether a button that copies <see cref="Value"/> follows it.
	/// </summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Copyable { get; init; }

	/// <summary>
	/// Gets the markup shown instead of <see cref="Value"/>, for example a link or a status chip.
	/// </summary>
	/// <value>A render fragment, or <see langword="null"/> to show <see cref="Value"/>.</value>
	public RenderFragment? Content { get; init; }
}
