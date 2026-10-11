// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.TestDoubles;

/// <summary>
/// An <see cref="ISapGuiRotAccessor"/> that returns a prepared object and records the display names it was asked for.
/// </summary>
/// <param name="result">The object to return, or <see langword="null"/> when nothing is running.</param>
internal sealed class FakeRotAccessor(object? result) : ISapGuiRotAccessor
{
	/// <summary>Gets the display names that were requested.</summary>
	internal List<string> Requests { get; } = [];

	/// <inheritdoc />
	public object? TryGetObject(string displayName)
	{
		Requests.Add(displayName);
		return result;
	}
}
