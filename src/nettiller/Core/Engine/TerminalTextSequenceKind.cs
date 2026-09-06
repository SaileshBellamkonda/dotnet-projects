// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// What the characters that start at an escape character are, as far as the removal of terminal control sequences is concerned.
/// </summary>
internal enum TerminalTextSequenceKind
{
	None,

	Removed,

	NextLine,

	InsertLine,
}
