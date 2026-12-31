// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A URI reference, kept as its text.
/// </summary>
public sealed class LodeUri : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="text">The text.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="text"/> is no URI reference.</exception>
	public LodeUri(string text)
		: base(LodeKind.Uri)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The text.</value>
	public string Text { get; }
}
