// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Check;

/// <summary>
/// Tells the files that change how every project builds, though no project names them.
/// </summary>
internal static class BuildWideFiles
{
	private static readonly string[] _names = ["global.json", ".editorconfig", ".globalconfig", "nuget.config", "packages.lock.json"];
	private static readonly string[] _extensions = [".props", ".targets", ".rsp", ".ruleset", ".sln", ".slnx", ".slnf"];

	public static bool Contains(string path)
		=> _names.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
			|| _extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}
