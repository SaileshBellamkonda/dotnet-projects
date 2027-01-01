// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AnalyzerSources;

/// <summary>
/// The member uses that reach the file system. Types are named instead of judged by namespace, so path string work is not matched.
/// </summary>
internal static class FileSystemUses
{
	/// <summary>
	/// Says whether a use reaches the file system.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	public static bool Matches(MemberUse use)
		=> use.IsOn("System.IO", "File")
		|| use.IsOn("System.IO", "Directory")
		|| TypeNames.DerivesFrom(use.CalledOn, "System.IO", "FileStream")
		|| OpensAPath(use)
		|| TouchesAFileEntry(use);

	// A reader or writer over a path opens the file; over a stream it only reads what it was given.
	private static bool OpensAPath(MemberUse use)
		=> use.Name == WellKnownMemberNames.InstanceConstructorName
		&& (use.IsOn("System.IO", "StreamReader") || use.IsOn("System.IO", "StreamWriter"))
		&& use.Member is IMethodSymbol { Parameters.Length: > 0 } constructor
		&& constructor.Parameters[0].Type.SpecialType == SpecialType.System_String;

	// Making a FileInfo or DirectoryInfo and reading the parts of its path is path string work; the rest asks the disk.
	private static bool TouchesAFileEntry(MemberUse use)
		=> use.Name is not (WellKnownMemberNames.InstanceConstructorName or "Name" or "FullName" or "Extension" or "DirectoryName"
			or "Directory" or "Parent" or "Root" or "ToString" or "GetHashCode" or "Equals" or "GetType")
		&& TypeNames.DerivesFrom(use.Target, "System.IO", "FileSystemInfo");
}
