// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// One result of a test report.
/// </summary>
/// <param name="Name">The display name of the test.</param>
/// <param name="Outcome">The outcome as the report writes it.</param>
internal sealed record TrxResult(string Name, string Outcome);

/// <summary>
/// Reads TRX test reports.
/// </summary>
internal static class TrxReport
{
	/// <summary>
	/// Reads the results of a report.
	/// </summary>
	/// <param name="path">The report file.</param>
	/// <returns>The results in the order of the report.</returns>
	public static IReadOnlyList<TrxResult> Read(string path) =>
	[
		.. XDocument.Load(path)
			.Descendants()
			.Where(static element => element.Name.LocalName == "UnitTestResult")
			.Select(static element => new TrxResult(
				(string?)element.Attribute("testName") ?? "",
				(string?)element.Attribute("outcome") ?? "")),
	];
}
