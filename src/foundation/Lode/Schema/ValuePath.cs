// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Schema;

/// <summary>
/// The way from the root to a value, written out only when a diagnostic needs it.
/// </summary>
/// <param name="parent">The way to the container, or <see langword="null"/> below the root.</param>
/// <param name="key">The key in a map, or <see langword="null"/> for an element of a list.</param>
/// <param name="index">The position in a list.</param>
internal sealed class ValuePath(ValuePath? parent, string? key, int index = 0)
{
	/// <inheritdoc/>
	public override string ToString()
	{
		Stack<ValuePath> steps = new();
		for (ValuePath? step = this; step is not null; step = step.Parent)
		{
			steps.Push(step);
		}

		StringBuilder text = new();
		foreach (ValuePath step in steps)
		{
			step.Append(text);
		}

		return text.ToString();
	}

	private ValuePath? Parent { get; } = parent;

	private void Append(StringBuilder text)
	{
		if (key is null)
		{
			text.Append(CultureInfo.InvariantCulture, $"[{index}]");
		}
		else if (key.Length > 0 && (char.IsAsciiLetter(key[0]) || key[0] == '_') && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
		{
			text.Append(text.Length > 0 ? "." : string.Empty).Append(key);
		}
		else
		{
			text.Append("[\"").Append(key).Append("\"]");
		}
	}
}
