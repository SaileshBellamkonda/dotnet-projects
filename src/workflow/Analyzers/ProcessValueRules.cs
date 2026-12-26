// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// The rule about values that differ from one process to the next: string hash codes, <c>HashCode</c> and process and
/// thread ids.
/// </summary>
internal static class ProcessValueRules
{
	/// <summary>
	/// Finds the rule a member use breaks.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns>The rule, or <see langword="null"/> when none applies.</returns>
	public static DiagnosticDescriptor? Match(MemberUse use)
	{
		bool perProcess = use.Name switch
		{
			"GetHashCode" => TypeNames.Is(use.Target, "System", "String") || use.IsOn("System", "String") || HashesWithAStringComparer(use),

			// Only the members that produce a value, so one computation is reported once.
			"Combine" or "ToHashCode" => use.IsOn("System", "HashCode"),
			"ProcessId" or "CurrentManagedThreadId" => use.IsOn("System", "Environment"),
			"Id" => use.IsOnDerived("System.Diagnostics", "Process"),
			"ManagedThreadId" or "GetCurrentProcessorId" => use.IsOn("System.Threading", "Thread"),
			_ => false,
		};

		return perProcess ? DiagnosticDescriptors.ProcessValue : null;
	}

	// The overload with a value to hash, of the string comparers and of the comparer of strings.
	private static bool HashesWithAStringComparer(MemberUse use)
		=> use.ParameterCount == 1
		&& (use.IsOnDerived("System", "StringComparer")
			|| ((use.IsOn("System.Collections.Generic", "EqualityComparer") || use.IsOn("System.Collections.Generic", "IEqualityComparer"))
				&& use.Type.TypeArguments.Length == 1
				&& use.Type.TypeArguments[0].SpecialType == SpecialType.System_String));
}
