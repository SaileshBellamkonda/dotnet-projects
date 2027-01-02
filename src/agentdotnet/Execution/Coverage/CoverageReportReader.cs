// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml;
using System.Xml.Linq;

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Reads the reports of a mapping run: the executed files of a Cobertura report and the classes of a TRX report.
/// </summary>
internal static class CoverageReportReader
{
	/// <summary>
	/// Gets the full paths of the files with a line that was executed.
	/// </summary>
	public static IReadOnlyList<string> ReadCoveredFiles(string path)
	{
		XDocument document = Load(path);
		string[] sources = [.. document.Descendants("source").Select(static source => source.Value).Where(static source => source.Length > 0)];
		return
		[
			.. document.Descendants("class")
				.Where(static type => type.Descendants("line").Any(static line => long.TryParse((string?)line.Attribute("hits"), out long hits) && hits > 0))
				.Select(static type => (string?)type.Attribute("filename"))
				.OfType<string>()
				.SelectMany(file => Path.IsPathRooted(file) || sources.Length == 0
					? [file]
					: sources.Select(source => Path.Join(source, file)).Where(File.Exists))
				.Select(Path.GetFullPath)
				.Distinct(StringComparer.Ordinal),
		];
	}

	/// <summary>
	/// Gets the names of the test classes of a TRX report.
	/// </summary>
	public static IReadOnlyList<string> ReadTestClasses(string path)
		=>
		[
			.. Load(path).Descendants()
				.Where(static element => element.Name.LocalName == "TestMethod")
				.Select(static element => (string?)element.Attribute("className"))
				.OfType<string>()
				.Distinct(StringComparer.Ordinal),
		];

	// A report is written by repository code, so a DTD is neither expanded nor fetched.
	private static XDocument Load(string path)
	{
		using XmlReader reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
		return XDocument.Load(reader);
	}
}
