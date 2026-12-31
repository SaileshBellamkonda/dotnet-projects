// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Reading;

/// <summary>
/// An open construct of the full profile.
/// </summary>
internal abstract class SyntaxFrame : Frame
{
	/// <summary>Goes on with the construct.</summary>
	/// <param name="parser">The parser; its value is the one that the construct asked for, if it asked for one.</param>
	public abstract void Run(ref Parser parser);
}
