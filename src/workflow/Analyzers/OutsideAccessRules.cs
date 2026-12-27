// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// The rule about reaching outside the workflow: files, the network, databases, processes, the console and the
/// environment. It names the types it judges instead of guessing by namespace, so path string work is not reported.
/// </summary>
internal static class OutsideAccessRules
{
	/// <summary>
	/// Finds the rule a member use breaks.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns>The rule, or <see langword="null"/> when none applies.</returns>
	public static DiagnosticDescriptor? Match(MemberUse use)
		=> UsesAStaticResource(use) || UsesAClient(use) || OpensAPath(use) || TouchesAFileEntry(use)
			? DiagnosticDescriptors.OutsideAccess
			: null;

	private static bool UsesAStaticResource(MemberUse use)
	{
		if (use.IsOn("System.IO", "File") || use.IsOn("System.IO", "Directory") || use.IsOn("System", "Console") || use.IsOn("System.Net", "Dns"))
		{
			return true;
		}

		if (use.IsOnDerived("System.Diagnostics", "Process"))
		{
			return true;
		}

		// The new line string of the platform is the one member of Environment that reaches nothing.
		return use.IsOn("System", "Environment") && use.Name != "NewLine";
	}

	// Creating one of these or calling it does the access; reading its settings does not.
	private static bool UsesAClient(MemberUse use)
	{
		if (!use.IsMethod || use.Type.SpecialType == SpecialType.System_Object)
		{
			return false;
		}

		ITypeSymbol target = use.Target;

		return TypeNames.DerivesFrom(target, "System.Net.Http", "HttpClient")
			|| TypeNames.DerivesFrom(target, "System.Net.Sockets", "Socket")
			|| TypeNames.DerivesFrom(target, "System.Net.Sockets", "TcpClient")
			|| TypeNames.DerivesFrom(target, "System.Net.Sockets", "UdpClient")
			|| TypeNames.DerivesFrom(target, "System.IO", "FileStream")
			|| IsData(target, "DbConnection", "IDbConnection")
			|| IsData(target, "DbCommand", "IDbCommand");
	}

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

	private static bool IsData(ITypeSymbol type, string baseName, string interfaceName)
		=> TypeNames.DerivesFrom(type, "System.Data.Common", baseName) || TypeNames.Is(type, "System.Data", interfaceName);
}
