// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// One recorded line of a recording that is replayed in fuzzy mode: the template that a written line has to match, and the reads that answer it.
/// </summary>
/// <param name="template">The regular expression that has to match the whole written line.</param>
internal sealed class FuzzyLine(Regex template)
{
	/// <summary>Gets the regular expression that has to match the whole written line.</summary>
	/// <value>An expression that is anchored at both ends, with a match timeout.</value>
	internal Regex Template => template;

	/// <summary>Gets the reads that answer the line, in the recorded order, with the delay that each has from the moment the line is matched.</summary>
	/// <value>The reads of every recorded write that ends in this line.</value>
	internal List<ReplayEvent> Events { get; } = [];
}
