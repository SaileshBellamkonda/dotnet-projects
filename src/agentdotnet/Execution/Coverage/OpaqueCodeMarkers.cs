// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Finds code that lets a test depend on workspace code which the coverage of its process does not show.
/// </summary>
/// <remarks>
/// A child process and the content of a container image or mount are not covered, and reflection over an assembly reads
/// types that were never executed. A text that only looks like one of these counts too, which costs time and no test.
/// </remarks>
internal static partial class OpaqueCodeMarkers
{
	public static bool IsFound(string source) => Markers().IsMatch(source);

	[GeneratedRegex(
		@"\bProcess\s*\.\s*Start\s*\(|\bProcessStartInfo\b|\bnew\s+Process\b|\bProcess\s+\w+\s*=\s*new\b"
		+ @"|\bImageFromDockerfileBuilder\b|\.\s*With(BindMount|ResourceMapping|Dockerfile\w*)\s*\(|(?i:container)\w*\s*\.\s*CopyAsync\s*\("
		+ @"|\bAssembly\s*\.\s*Load|\bAssemblyLoadContext\b|\.\s*Get(Exported)?Types\s*\(",
		RegexOptions.ExplicitCapture,
		1000)]
	private static partial Regex Markers();
}
