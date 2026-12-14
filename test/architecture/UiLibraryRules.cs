// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Keeps out the component library that the UI projects no longer use: no project, props, source, style or script file
/// names it, and no package version is pinned for it.
/// </summary>
/// <remarks>
/// <para>
/// A finding is the id or namespace of the library in any casing, one of its type or method names (the prefix followed by
/// an upper-case letter) and one of its style classes or custom properties (the prefix in lower case followed by a
/// hyphen). Comments count too.
/// </para>
/// <para>
/// The name is put together from two pieces, so that neither this file nor its tests hold it.
/// </para>
/// </remarks>
internal static partial class UiLibraryRules
{
	/// <summary>
	/// The name that findings of this rule start with.
	/// </summary>
	public const string RULE = "ui-library";

	/// <summary>
	/// The prefix of the type and method names of the library.
	/// </summary>
	public const string TYPE_PREFIX = "M" + "ud";

	/// <summary>
	/// The prefix of the style classes and custom properties of the library.
	/// </summary>
	public const string CLASS_PREFIX = "m" + "ud";

	/// <summary>
	/// The id of the package of the library, which is its root namespace too.
	/// </summary>
	public const string PACKAGE_ID = TYPE_PREFIX + "Blazor";

	/// <summary>
	/// The file at the repository root that pins the package versions.
	/// </summary>
	public const string PACKAGE_VERSIONS = "Directory.Packages.props";

	private static readonly FrozenSet<string> _extensions = FrozenSet.Create(
		StringComparer.OrdinalIgnoreCase,
		".cs", ".csproj", ".cshtml", ".css", ".js", ".mjs", ".props", ".ps1", ".razor", ".targets", ".ts");

	/// <summary>
	/// Gets the folders the rule judges.
	/// </summary>
	public static ImmutableArray<string> ScannedFolders { get; } = ["benchmark", "build", "samples", "src", "test"];

	/// <summary>
	/// Lists the files the rule judges: the tracked project, props, source, style and script files of the scanned folders,
	/// and the file of the package versions.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <returns>The repository-relative paths.</returns>
	public static IReadOnlyList<string> Enumerate(string repositoryRoot)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);

		return
		[
			PACKAGE_VERSIONS,
			.. ScannedFolders
				.SelectMany(folder => RepositoryFiles.Enumerate(repositoryRoot, folder))
				.Where(static path => _extensions.Contains(Path.GetExtension(path))),
		];
	}

	/// <summary>
	/// Judges one file.
	/// </summary>
	/// <param name="relativePath">The repository-relative path.</param>
	/// <param name="text">The text of the file.</param>
	/// <returns>One finding per line that names the library, in line order.</returns>
	public static IReadOnlyList<SourceViolation> Scan(string relativePath, string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
		ArgumentNullException.ThrowIfNull(text);

		List<SourceViolation> violations = [];
		int line = 0;

		foreach (ReadOnlySpan<char> content in text.AsSpan().EnumerateLines())
		{
			line++;

			if (LibraryName().IsMatch(content))
			{
				violations.Add(new SourceViolation(relativePath, line, RULE, "the line names a component library that the UI does not use"));
			}
		}

		return violations;
	}

	[GeneratedRegex(
		$@"(?i:{PACKAGE_ID})|{TYPE_PREFIX}(?=[A-Z])|(?<![A-Za-z]){CLASS_PREFIX}-(?=[a-z])",
		RegexOptions.CultureInvariant,
		2000)]
	private static partial Regex LibraryName();
}
