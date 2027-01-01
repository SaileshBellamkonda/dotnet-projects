// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Reading;

/// <summary>
/// A tag whose payload is read.
/// </summary>
internal sealed class TagFrame : Frame
{
	/// <summary>Gets the name of the tag.</summary>
	/// <value>The name without the <c>@</c>.</value>
	public required string Name { get; init; }

	/// <summary>Gets where the tag starts.</summary>
	/// <value>The position of its <c>@</c>.</value>
	public required TextPosition Start { get; init; }
}
