// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml;
using System.Xml.Linq;

using GoldBull.AgentDotNet.Execution.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Reads a TRX test report. Its text comes from tests, so it is data: redacted and capped.
/// </summary>
internal static class TrxReader
{
	private const int NAME_LENGTH = 300;
	private const int MESSAGE_LENGTH = 500;
	private const int STACK_LINES = 5;
	private const int STACK_LENGTH = 800;

	private static readonly XNamespace _namespace = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";

	public static TrxSummary Read(string path)
	{
		XDocument report;
		using (XmlReader reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
		{
			report = XDocument.Load(reader);
		}

		if (report.Root?.Name != _namespace + "TestRun")
		{
			throw new XmlException("The file is not a TRX report.");
		}

		int passed = 0;
		int skipped = 0;
		List<TestFailure> failures = [];
		Dictionary<string, string> methods = Methods(report.Root);
		foreach (XElement result in report.Root.Elements(_namespace + "Results").Elements(_namespace + "UnitTestResult"))
		{
			switch ((string?)result.Attribute("outcome"))
			{
				case "Passed":
					passed++;
					break;
				case "NotExecuted":
					skipped++;
					break;
				default:
					failures.Add(Failure(result, methods));
					break;
			}
		}

		return new TrxSummary(passed, failures.Count, skipped, failures);
	}

	// The class and method of each test definition, by the id that its result names.
	private static Dictionary<string, string> Methods(XElement root)
	{
		Dictionary<string, string> methods = new(StringComparer.Ordinal);
		foreach (XElement test in root.Elements(_namespace + "TestDefinitions").Elements(_namespace + "UnitTest"))
		{
			XElement? method = test.Element(_namespace + "TestMethod");
			if ((string?)test.Attribute("id") is string id
				&& (string?)method?.Attribute("className") is string type
				&& (string?)method.Attribute("name") is string name)
			{
				string full = Line(type + "." + name);

				// Not cut: a shortened name would name no test.
				if (full.Length <= NAME_LENGTH)
				{
					methods.TryAdd(id, full);
				}
			}
		}

		return methods;
	}

	private static TestFailure Failure(XElement result, Dictionary<string, string> methods)
	{
		XElement? error = result.Element(_namespace + "Output")?.Element(_namespace + "ErrorInfo");
		string? stack = (string?)error?.Element(_namespace + "StackTrace");

		// Redacted before it is cut, so that a cut cannot split a secret from the name that marks it.
		return new TestFailure(
			Cut(Line((string?)result.Attribute("testName") ?? "(unnamed test)"), NAME_LENGTH),
			Cut(Line((string?)error?.Element(_namespace + "Message") ?? string.Empty), MESSAGE_LENGTH),
			stack is null ? null : Cut(string.Join('\n', SecretRedactor.Redact(stack).ReplaceLineEndings("\n").Split('\n').Take(STACK_LINES)), STACK_LENGTH))
		{
			Method = (string?)result.Attribute("testId") is string id ? methods.GetValueOrDefault(id) : null,
		};
	}

	private static string Line(string text) => SecretRedactor.Redact(text).ReplaceLineEndings(" ").Trim();

	private static string Cut(string text, int length) => text.Length <= length ? text : text[..(length - 3)] + "...";
}
