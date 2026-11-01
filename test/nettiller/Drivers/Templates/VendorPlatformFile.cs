// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Reads the platform file of a template folder, which lists the template platforms whose templates the folder keeps. A line holds a platform name, optionally followed by the marker <c>no-templates</c>; <c>#</c> starts a comment
/// that runs to the end of the line, and blank lines are ignored.
/// </summary>
/// <remarks>
/// The bundle of the template engine has a reader of the same format in its own test project. A test project does not link source files of another one, so this project reads the format itself; the platform lines of the real folders are
/// compared with the template platforms of the driver registry in both projects, so a difference in the reading shows up there.
/// </remarks>
internal static class VendorPlatformFile
{
	/// <summary>The name of the platform file.</summary>
	internal const string FILE_NAME = "bundle-platforms.txt";

	/// <summary>The marker that follows a platform name to say that the folder has no template for that platform on purpose.</summary>
	internal const string NO_TEMPLATES_MARKER = "no-templates";

	private const char COMMENT_MARK = '#';

	/// <summary>Reads the platforms of a platform file, in the order of the file.</summary>
	/// <param name="path">The path of the file.</param>
	/// <returns>The listed platforms.</returns>
	/// <exception cref="FileNotFoundException">The file does not exist.</exception>
	/// <exception cref="FormatException">A line is not a platform line; the message names the file.</exception>
	internal static IReadOnlyList<ListedPlatform> Read(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		if (!File.Exists(path))
		{
			throw new FileNotFoundException("The platform file does not exist.", path);
		}

		try
		{
			return Parse(File.ReadAllLines(path));
		}
		catch (FormatException error)
		{
			throw new FormatException("The platform file '" + path + "' is malformed: " + error.Message, error);
		}
	}

	/// <summary>Reads the platforms from the lines of a platform file, in the order of the lines.</summary>
	/// <param name="lines">The lines of the file, without their line breaks.</param>
	/// <returns>The listed platforms.</returns>
	/// <exception cref="FormatException">A line is not a platform line.</exception>
	internal static IReadOnlyList<ListedPlatform> Parse(IEnumerable<string> lines)
	{
		ArgumentNullException.ThrowIfNull(lines);

		List<ListedPlatform> platforms = [];
		foreach (string rawLine in lines)
		{
			string line = rawLine;
			int comment = line.IndexOf(COMMENT_MARK, StringComparison.Ordinal);
			if (comment >= 0)
			{
				line = line[..comment];
			}

			string[] tokens = line.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
			if (tokens.Length == 0)
			{
				continue;
			}

			if (tokens.Length > 2 || (tokens.Length == 2 && !string.Equals(tokens[1], NO_TEMPLATES_MARKER, StringComparison.Ordinal)))
			{
				throw new FormatException("Not a platform line: '" + rawLine + "'.");
			}

			platforms.Add(new ListedPlatform(tokens[0], tokens.Length == 2));
		}

		return platforms;
	}
}
