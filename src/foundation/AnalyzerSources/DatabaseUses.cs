// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AnalyzerSources;

/// <summary>
/// The member uses that reach a database.
/// </summary>
internal static class DatabaseUses
{
	/// <summary>
	/// Says whether a use reaches a database.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	public static bool Matches(MemberUse use) => IsData(use.CalledOn, "DbConnection", "IDbConnection") || IsData(use.CalledOn, "DbCommand", "IDbCommand");

	private static bool IsData(ITypeSymbol? type, string baseName, string interfaceName)
		=> TypeNames.DerivesFrom(type, "System.Data.Common", baseName) || TypeNames.Is(type, "System.Data", interfaceName);
}
