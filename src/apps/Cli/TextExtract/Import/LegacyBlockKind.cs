// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// What the state header above a rule line opened.
/// </summary>
internal enum LegacyBlockKind
{
	/// <summary>
	/// No block is open: before the first header, or after a blank line.
	/// </summary>
	None = 0,

	/// <summary>
	/// An ordinary state: its rule lines are written.
	/// </summary>
	Ordinary = 1,

	/// <summary>
	/// A state with a bad or repeated name: its rule lines are read and checked but not written.
	/// </summary>
	Invalid = 2,

	/// <summary>
	/// The reserved state <c>EOF</c> or <c>End</c>, which cannot hold rules.
	/// </summary>
	Reserved = 3,
}
