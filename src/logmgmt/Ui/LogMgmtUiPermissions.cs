// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Ui;

/// <summary>The permissions of the log module.</summary>
/// <remarks>Nothing here protects data: the log API checks every call itself and says what the caller may read.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class LogMgmtUiPermissions
{
	/// <summary>Opening the log search.</summary>
	public const string SEARCH = "ui.search";

	/// <summary>Opening the holds and partitions page.</summary>
	public const string RETENTION = "ui.retention";
}
