// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The parts of the repository the SSH rules read.
/// </summary>
internal static class SshRepositoryFiles
{
	/// <summary>The folder of the <c>ssh</c> product.</summary>
	public const string SOURCE_FOLDER = "src/ssh";

	/// <summary>The folder of the tests of the <c>ssh</c> product.</summary>
	public const string TEST_FOLDER = "test/ssh";

	/// <summary>
	/// Reads the tracked text files below some folders.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="folders">The repository-relative folders.</param>
	/// <returns>The path and the text of each file that is not binary.</returns>
	public static IEnumerable<(string Path, string Text)> Texts(string repositoryRoot, params IReadOnlyList<string> folders) =>
		folders
			.SelectMany(folder => RepositoryFiles.Enumerate(repositoryRoot, folder))
			.Select(path => (Path: path, Text: RepositoryFiles.ReadText(repositoryRoot, path)))
			.Where(static file => file.Text is not null)
			.Select(static file => (file.Path, file.Text!));

	/// <summary>
	/// Parses the tracked C# files below some folders.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="folders">The repository-relative folders.</param>
	/// <returns>One parsed file for each.</returns>
	public static IEnumerable<CSharpSourceFile> Sources(string repositoryRoot, params IReadOnlyList<string> folders) =>
		Texts(repositoryRoot, folders)
			.Where(static file => file.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(static file => CSharpSourceFile.Parse(file.Path, file.Text));

	/// <summary>
	/// Reports whether a file is an MSBuild project, props or targets file.
	/// </summary>
	/// <param name="path">The path of the file.</param>
	/// <returns><see langword="true"/> for a build file.</returns>
	public static bool IsBuildFile(string path) =>
		path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
		|| path.EndsWith(".props", StringComparison.OrdinalIgnoreCase)
		|| path.EndsWith(".targets", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Lists the project files below a folder. The disk is read, as the project graph does, so a project is judged before
	/// it is committed.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="folder">The repository-relative folder; it may be missing.</param>
	/// <returns>The absolute paths, in ordinal order.</returns>
	public static IReadOnlyList<string> ProjectFiles(string repositoryRoot, string folder)
	{
		string directory = Path.Combine(repositoryRoot, folder);

		return !Directory.Exists(directory)
			? []
			:
			[
				.. Directory.EnumerateFiles(directory, "*.csproj", SearchOption.AllDirectories)
					.Where(file => !ProjectReferenceGraph.IsInExcludedDirectory(repositoryRoot, file))
					.Order(StringComparer.Ordinal),
			];
	}

	/// <summary>
	/// Gets a path relative to the repository root, with forward slashes.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="path">The absolute path.</param>
	/// <returns>The relative path.</returns>
	public static string Relative(string repositoryRoot, string path) => Path.GetRelativePath(repositoryRoot, path).Replace('\\', '/');
}
