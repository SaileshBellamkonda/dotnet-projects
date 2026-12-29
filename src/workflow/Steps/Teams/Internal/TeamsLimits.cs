// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Bounds of what the Teams steps take from an answer.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class TeamsLimits
{
	/// <summary>The longest code or text of a refusal that a failure holds, in UTF-16 characters. An id is kept whole, or it could not be used.</summary>
	public const int MAX_TEXT_LENGTH = 256;
}
