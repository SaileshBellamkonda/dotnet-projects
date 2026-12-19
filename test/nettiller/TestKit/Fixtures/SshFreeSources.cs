// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// Checks source files for the names of the SSH package. The test projects see that package through this kit and its namespace is a global using, so the compiler cannot say whether a file uses it.
/// </summary>
internal static class SshFreeSources
{
	/// <summary>Fails the test when a file names the namespace or a type of the SSH package.</summary>
	/// <param name="paths">The files, relative to the folder of the solution.</param>
	internal static void Assert(params string[] paths)
	{
		// The types that the package itself declares: a nested type is reached through its outer one, and source generators add types in namespaces of their own.
		string[] types =
		[
			.. typeof(SshOptions).Assembly.GetTypes()
				.Where(static type => !type.IsNested && type.Namespace?.StartsWith("GoldBull.NetTiller.Protocol.Ssh", StringComparison.Ordinal) == true)
				.Select(static type => Regex.Escape(type.Name.Split('`')[0])),
		];
		Regex names = new($@"\b(?:Protocol\.Ssh|{string.Join('|', types)})\b", RegexOptions.None, TimeSpan.FromSeconds(10));

		foreach (string path in paths)
		{
			Xunit.Assert.DoesNotMatch(names, File.ReadAllText(Path.Combine(SourceTree.RepositoryRoot, path)));
		}
	}
}
