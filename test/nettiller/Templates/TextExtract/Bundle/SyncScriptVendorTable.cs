// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Bundle;

/// <summary>
/// Reads the vendor table at the top of the sync script as plain text and holds it to the platform files of the repository: the table copies the platform lines of the shared platform file, so the two must say the same, and nothing else pins them.
/// </summary>
/// <remarks>
/// <para>
/// The rule: the platforms of the rows that have not moved, and the platforms that belong to no vendor, are the lines of the shared platform file, and nothing else; a row that has moved has a folder of its own below the vendor root whose platform file holds
/// the lines of the row and no other, and none of its platforms is in the shared file. The table is the source of the platform file that the script writes for a moved vendor, so the committed file of the vendor must be the file the script would write. A vendor folder that holds a platform file has a row, whether or not it is marked moved, so a vendor cannot ship templates without the table knowing it.
/// </para>
/// </remarks>
internal static partial class SyncScriptVendorTable
{
	/// <summary>The repository-relative path of the sync script.</summary>
	internal const string SCRIPT_PATH = "scripts/pwsh/Sync-NtcTemplates.ps1";

	/// <summary>The repository-relative path of the platform file of the shared bundle.</summary>
	internal const string SHARED_PLATFORM_FILE = "src/nettiller/Templates/TextExtract/bundle-platforms.txt";

	/// <summary>The repository-relative path of the folder that holds the projects of the vendors.</summary>
	internal const string VENDOR_ROOT = "src/nettiller/Drivers";

	private const string TABLE_START = "$vendors = @(";

	private const string ROW_START = "[pscustomobject]@{";

	/// <summary>Reads the rows of the vendor table from the text of the script.</summary>
	/// <param name="scriptText">The text of the script.</param>
	/// <returns>The rows, in the order of the table.</returns>
	/// <exception cref="FormatException">The script holds no table, or a row lacks its name, its platforms or its moved flag.</exception>
	internal static IReadOnlyList<VendorTableRow> Parse(string scriptText)
	{
		ArgumentNullException.ThrowIfNull(scriptText);

		string text = scriptText.Replace("\r\n", "\n", StringComparison.Ordinal);
		int start = text.IndexOf(TABLE_START, StringComparison.Ordinal);
		if (start < 0)
		{
			throw new FormatException("The script holds no vendor table (" + TABLE_START + ").");
		}

		int end = text.IndexOf("\n);", start, StringComparison.Ordinal);
		string table = end < 0 ? text[start..] : text[start..end];
		List<VendorTableRow> rows = [];
		foreach (string row in table.Split(ROW_START, StringSplitOptions.None).Skip(1))
		{
			Match name = NameField().Match(row);
			Match platforms = PlatformsField().Match(row);
			Match moved = MovedField().Match(row);
			if (!name.Success || !platforms.Success || !moved.Success)
			{
				throw new FormatException("A row of the vendor table lacks its Name, its Platforms or its Moved: '" + row.Trim() + "'.");
			}

			rows.Add(new VendorTableRow(
				name.Groups["name"].Value,
				[.. QuotedText().Matches(platforms.Groups["list"].Value).Select(static quoted => quoted.Groups["text"].Value)],
				string.Equals(moved.Groups["moved"].Value, "true", StringComparison.Ordinal)));
		}

		return rows;
	}

	/// <summary>Compares the table with the platform files.</summary>
	/// <param name="rows">The rows of the table.</param>
	/// <param name="shared">The lines of the platform file of the shared bundle, comments and blank lines left out, each reduced to its platform and marker.</param>
	/// <param name="vendorFiles">The lines of the platform file inside the folder of each vendor that has one, found by scanning the folders of the vendors and not by walking the rows, by vendor name, in the same reduced form.</param>
	/// <param name="unowned">The platform lines that belong to no vendor and stay in the shared file.</param>
	/// <returns>One message for each difference; empty when the table and the files agree.</returns>
	internal static string[] Violations(IReadOnlyList<VendorTableRow> rows, IReadOnlyList<string> shared, IReadOnlyDictionary<string, IReadOnlyList<string>> vendorFiles, IReadOnlyList<string> unowned)
	{
		ArgumentNullException.ThrowIfNull(rows);
		ArgumentNullException.ThrowIfNull(shared);
		ArgumentNullException.ThrowIfNull(vendorFiles);
		ArgumentNullException.ThrowIfNull(unowned);

		List<string> found = [];
		foreach (VendorTableRow row in rows)
		{
			if (row.Moved)
			{
				if (!vendorFiles.TryGetValue(row.Name, out IReadOnlyList<string>? lines))
				{
					found.Add("vendor " + row.Name + " is marked moved, and has no platform file inside its template folder");
				}
				else if (!lines.Order(StringComparer.Ordinal).SequenceEqual(row.Platforms.Order(StringComparer.Ordinal), StringComparer.Ordinal))
				{
					found.Add("vendor " + row.Name + " is marked moved, and the platform file of its folder lists " + string.Join(", ", lines) + " where the table says " + string.Join(", ", row.Platforms));
				}

				found.AddRange(row.Platforms
					.Where(platform => shared.Contains(platform, StringComparer.Ordinal))
					.Select(platform => "vendor " + row.Name + " is marked moved, and the shared platform file still lists '" + platform + "'"));
			}
			else
			{
				found.AddRange(row.Platforms
					.Where(platform => !shared.Contains(platform, StringComparer.Ordinal))
					.Select(platform => "vendor " + row.Name + " is not marked moved, and the shared platform file does not list '" + platform + "'"));
				if (vendorFiles.ContainsKey(row.Name))
				{
					found.Add("vendor " + row.Name + " is not marked moved, and has a platform file inside its template folder");
				}
			}
		}

		found.AddRange(vendorFiles.Keys
			.Except(rows.Select(static row => row.Name), StringComparer.Ordinal)
			.Order(StringComparer.Ordinal)
			.Select(static name => "vendor " + name + " has a platform file inside its template folder, and no row in the vendor table"));

		string[] expected = [.. rows.Where(static row => !row.Moved).SelectMany(static row => row.Platforms).Concat(unowned).Distinct(StringComparer.Ordinal)];
		found.AddRange(shared.Except(expected, StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(static line => "the shared platform file lists '" + line + "', which no unmoved vendor of the table and no unowned platform has"));
		return [.. found];
	}

	/// <summary>Reduces the lines of a platform file to the platform lines: the comment of a line is cut, blank lines are dropped, and the blanks inside a line are collapsed to one.</summary>
	/// <param name="lines">The lines of the file.</param>
	/// <returns>The platform lines, each a name optionally followed by a blank and the marker.</returns>
	internal static string[] PlatformLines(IEnumerable<string> lines)
	{
		ArgumentNullException.ThrowIfNull(lines);

		return
		[
			.. lines
				.Select(static line => string.Join(' ', line.Split('#', 2)[0].Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries)))
				.Where(static line => line.Length > 0),
		];
	}

	[GeneratedRegex(@"Name\s*=\s*'(?<name>[A-Za-z0-9_]+)'", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex NameField();

	[GeneratedRegex(@"Platforms\s*=\s*@\((?<list>[^)]*)\)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex PlatformsField();

	[GeneratedRegex(@"Moved\s*=\s*\$(?<moved>true|false)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex MovedField();

	[GeneratedRegex(@"'(?<text>[^']*)'", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex QuotedText();
}
