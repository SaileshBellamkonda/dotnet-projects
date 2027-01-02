// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using GoldBull.AgentDotNet.Execution.Projects;

using Microsoft.Build.Globbing;

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Reads the files that a map of one test project rests on.
/// </summary>
internal static class CoverageInputs
{
	/// <summary>
	/// Reads the files of a test project and of what it references, keyed by their path in the workspace. Build outputs are
	/// left out, and so are irrelevant files that no project is built from.
	/// </summary>
	/// <param name="map">The projects of the solution.</param>
	/// <param name="root">The workspace root.</param>
	/// <param name="project">The test project.</param>
	/// <param name="irrelevantFiles">The globs of the files that select nothing.</param>
	/// <param name="known">Files read before, by full path, for projects that share them; it is filled.</param>
	public static Dictionary<string, CoverageInput> Read(
		ProjectMap map,
		string root,
		string project,
		IEnumerable<string> irrelevantFiles,
		Dictionary<string, CoverageInput>? known = null)
	{
		IMSBuildGlob[] irrelevant = [.. irrelevantFiles.Select(glob => MSBuildGlob.Parse(root, glob))];
		Dictionary<string, CoverageInput> inputs = new(PathResolver.Comparer);
		foreach (string file in map.FindFilesOf(map.ReferenceClosure(project)).Append(Path.Join(root, "global.json")))
		{
			if (Relative(root, file) is not string name
				|| !File.Exists(file)
				|| (irrelevant.Any(glob => glob.IsMatch(file)) && !map.IsBuiltFrom(file)))
			{
				continue;
			}

			if (known is null || !known.TryGetValue(file, out CoverageInput? input))
			{
				byte[] content = File.ReadAllBytes(file);
				string text = Encoding.UTF8.GetString(content);
				string? surface = file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? DeclarationSurface.Hash(text) : null;
				input = new CoverageInput(Convert.ToHexString(SHA256.HashData(content)), surface, DeclarationSurface.HidesElsewhere(file, text));
				known?.Add(file, input);
			}

			inputs[name] = input;
		}

		return inputs;
	}

	/// <summary>
	/// Gets the full path of a path in the workspace, with the separators of the platform.
	/// </summary>
	public static string Full(string root, string name) => Path.GetFullPath(Path.Join(root, name));

	/// <summary>
	/// Gets the path in the workspace with forward slashes, or <see langword="null"/> for a file outside it or in a build
	/// output folder.
	/// </summary>
	public static string? Relative(string root, string file)
	{
		string name = Path.GetRelativePath(root, file).Replace('\\', '/');
		if (Path.IsPathRooted(name) || name == ".." || name.StartsWith("../", StringComparison.Ordinal))
		{
			return null;
		}

		string[] segments = name.Split('/');
		return segments[..^1].Any(static segment => segment.Equals("obj", StringComparison.OrdinalIgnoreCase) || segment.Equals("bin", StringComparison.OrdinalIgnoreCase))
			? null
			: name;
	}
}
