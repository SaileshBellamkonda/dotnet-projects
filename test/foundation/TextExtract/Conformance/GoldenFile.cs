// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Finds, lists, reads, writes and deletes the golden data files that sit beside the conformance tests in the source tree. The tree is found by walking up from the folder of the test binaries to the solution file, so the golden files
/// need no entry in the project file (unlike the bundle and fixture folders, which the project file bakes into the assembly); this assumes that the test binaries are built inside the repository.
/// </summary>
internal static class GoldenFile
{
	/// <summary>The name of the environment variable that makes a golden test write its data files instead of comparing with them. Only the value <c>1</c> turns it on; it is never on by default.</summary>
	internal const string UPDATE_VARIABLE = "TEXTEXTRACT_GOLDEN_UPDATE";

	private const string UPDATE_VALUE = "1";
	private const string SOLUTION_FILE = "dotnet-projects.slnx";
	private const string GOLDEN_DIRECTORY = "test/foundation/TextExtract/Conformance/Golden";

	/// <summary>Gets a value indicating whether the environment variable asks for the golden data files to be regenerated.</summary>
	internal static bool IsUpdateRequested => string.Equals(Environment.GetEnvironmentVariable(UPDATE_VARIABLE), UPDATE_VALUE, StringComparison.Ordinal);

	/// <summary>Gets the path of the folder of the golden data files in the source tree.</summary>
	/// <returns>The absolute path, whether the folder exists or not.</returns>
	/// <exception cref="InvalidOperationException">The solution file is not above the test binaries.</exception>
	internal static string DirectoryPath()
	{
		return Path.Combine(FindRepositoryRoot(), GOLDEN_DIRECTORY.Replace('/', Path.DirectorySeparatorChar));
	}

	/// <summary>Gets the path of a golden data file in the source tree.</summary>
	/// <param name="fileName">The name of the file in the golden folder.</param>
	/// <returns>The absolute path, whether the file exists or not.</returns>
	/// <exception cref="InvalidOperationException">The solution file is not above the test binaries.</exception>
	internal static string PathOf(string fileName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

		return Path.Combine(DirectoryPath(), fileName);
	}

	/// <summary>Lists the golden data files that match a pattern.</summary>
	/// <param name="searchPattern">The pattern of the file names, with <c>*</c> for any characters.</param>
	/// <returns>The names of the files in ordinal order; empty when the golden folder does not exist.</returns>
	/// <exception cref="InvalidOperationException">The solution file is not above the test binaries.</exception>
	internal static IReadOnlyList<string> FileNames(string searchPattern)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(searchPattern);

		string directory = DirectoryPath();
		return Directory.Exists(directory) ? [.. Directory.EnumerateFiles(directory, searchPattern).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)] : [];
	}

	/// <summary>Reads a golden data file as UTF-8 with LF line ends, whatever line ends the checkout gave it.</summary>
	/// <param name="fileName">The name of the file in the golden folder.</param>
	/// <returns>The text of the file.</returns>
	/// <exception cref="FileNotFoundException">There is no such file.</exception>
	internal static string Read(string fileName)
	{
		return Utf8Text.ReadAllText(PathOf(fileName)).Replace("\r\n", "\n", StringComparison.Ordinal);
	}

	/// <summary>Writes a golden data file as UTF-8 without a byte-order mark, creating the folder when it is missing.</summary>
	/// <param name="fileName">The name of the file in the golden folder.</param>
	/// <param name="text">The text, which keeps its line ends.</param>
	internal static void Write(string fileName, string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		string path = PathOf(fileName);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
	}

	/// <summary>Deletes a golden data file; nothing happens when there is no such file.</summary>
	/// <param name="fileName">The name of the file in the golden folder.</param>
	internal static void Delete(string fileName)
	{
		File.Delete(PathOf(fileName));
	}

	private static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE)))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException("The solution file '" + SOLUTION_FILE + "' was not found above the test binaries.");
	}
}
