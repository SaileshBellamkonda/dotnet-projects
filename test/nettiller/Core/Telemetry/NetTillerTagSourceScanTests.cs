// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// A scan of the sources of <c>NetTiller.Core</c> for the places where a tag or an attribute is given a value: the key must be a constant of <see cref="NetTillerTelemetryNames"/> and the value must come from the one expression
/// that bounds it, so a free string has no path into a series or a span.
/// </summary>
/// <remarks>
/// The scan reads text, so it judges the shape of each call and not its data flow; the tests of the instruments and of the scope judge the values. Together they cover a tag from both sides.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerTagSourceScanTests
{
	/// <summary>The value expression each key may be given, and the files that may give it.</summary>
	private static readonly Dictionary<string, (string Value, string[] Files)> _allowed = new(StringComparer.Ordinal)
	{
		["TAG_DEVICE_TYPE"] = (@"^NetTillerTagValues\.DeviceType\(.*\)$", ["NetTillerMetrics.cs"]),
		["TAG_OUTCOME"] = (@"^NetTillerTagValues\.Outcome\(.*\)$", ["NetTillerMetrics.cs"]),
		["ATTRIBUTE_DEVICE_TYPE"] = (@"^_deviceType$", ["Telemetry/NetTillerOperationScope.cs"]),
		["ATTRIBUTE_OUTCOME"] = (@"^outcome$", ["Telemetry/NetTillerOperationScope.cs"]),
		["ATTRIBUTE_ERROR_TYPE"] = (@"^errorType$", ["Telemetry/NetTillerOperationScope.cs"]),
		["ATTRIBUTE_NETWORK_PROTOCOL_NAME"] = (@"^NetTillerTagValues\.Protocol\(.*\)$", ["NetTillerMetrics.cs", "Telemetry/NetTillerOperationScope.cs"]),
		["ATTRIBUTE_NETWORK_TRANSPORT"] = (@"^NetTillerTagValues\.Transport\(.*\)$", ["Telemetry/NetTillerOperationScope.cs"]),
		["ATTRIBUTE_OPERATION_ACCESS"] = (@"^NetTillerTagValues\.Access\(.*\)$", ["NetTillerMetrics.cs", "Telemetry/NetTillerOperationScope.cs"]),
		["ATTRIBUTE_OPERATION_NAME"] = (@"^NetTillerTagValues\.OperationName\(.*\)$", ["Telemetry/NetTillerOperationScope.cs"]),
		["ATTRIBUTE_SERVER_ADDRESS"] = (@"^_context\.Host$", ["Telemetry/NetTillerOperationScope.cs"]),
		["ATTRIBUTE_SERVER_PORT"] = (@"^_context\.Port$", ["Telemetry/NetTillerOperationScope.cs"]),
		["ATTRIBUTE_SESSION_ID"] = (@"^sessionId\.ToString\(""N"", CultureInfo\.InvariantCulture\)$", ["Telemetry/NetTillerOperationScope.cs"]),
		["ATTRIBUTE_EXCEPTION_TYPE"] = (@"^diagnostic\.ExceptionType$", ["Telemetry/NetTillerOperationScope.cs"]),
	};

	private static readonly Regex _keyUse = KeyUsePattern();

	private static readonly Regex _literalKey = LiteralKeyPattern();

	[GeneratedRegex(@"NetTillerTelemetryNames\.((?:TAG|ATTRIBUTE)_\w+)\s*,\s*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex KeyUsePattern();

	[GeneratedRegex(@"(SetTag|AddTag|new\s+KeyValuePair<string,\s*object\?>)\s*\(\s*""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex LiteralKeyPattern();

	private static IEnumerable<(string Relative, string Text)> Sources()
	{
		string root = ContractSources.ProductDirectory;
		string[] skipped = ["Protocol", "Templates", "obj", "bin"];
		foreach (string path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
		{
			string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
			if (relative.Split('/').Any(segment => skipped.Contains(segment, StringComparer.Ordinal)))
			{
				continue;
			}

			yield return (relative, File.ReadAllText(path));
		}
	}

	/// <summary>Reads the expression that starts at an index, up to the comma or the closing bracket that ends it.</summary>
	private static string ExpressionAt(string text, int start)
	{
		int depth = 0;
		bool inString = false;
		int index = start;
		for (; index < text.Length; index++)
		{
			char c = text[index];
			if (inString)
			{
				if (c == '\\')
				{
					index++;
				}
				else if (c == '"')
				{
					inString = false;
				}

				continue;
			}

			switch (c)
			{
				case '"':
					inString = true;
					break;
				case '(' or '[' or '{':
					depth++;
					break;
				case ')' or ']' or '}':
					if (depth == 0)
					{
						return text[start..index].Trim();
					}

					depth--;
					break;
				case ',' when depth == 0:
					return text[start..index].Trim();
			}
		}

		return text[start..index].Trim();
	}

	/// <summary>
	/// Verifies that the scan sees the call sites it is meant to judge.
	/// </summary>
	[Fact]
	public void Scan_FindsTheCallSitesOfTheEngine()
	{
		// Arrange and Act
		List<string> keys = [.. Sources().SelectMany(source => _keyUse.Matches(source.Text).Select(static match => match.Groups[1].Value))];

		// Assert
		Assert.Contains("TAG_DEVICE_TYPE", keys);
		Assert.Contains("TAG_OUTCOME", keys);
		Assert.Contains("ATTRIBUTE_SERVER_ADDRESS", keys);
		Assert.Contains("ATTRIBUTE_ERROR_TYPE", keys);
		Assert.Contains("ATTRIBUTE_OPERATION_ACCESS", keys);
		Assert.Contains("ATTRIBUTE_OPERATION_NAME", keys);
	}

	/// <summary>
	/// Verifies that no tag or attribute is created with a key written as a literal: a key is always a constant of the telemetry names, so it is in the catalogue.
	/// </summary>
	[Fact]
	public void NoTagIsCreatedWithALiteralKey()
	{
		// Arrange and Act
		List<string> offenders = [.. Sources().Where(static source => _literalKey.IsMatch(source.Text)).Select(static source => source.Relative)];

		// Assert
		Assert.Empty(offenders);
	}

	/// <summary>
	/// Verifies that every value given to a tag or an attribute comes from the expression that bounds it, in the file that is meant to give it.
	/// </summary>
	[Fact]
	public void EveryTagValue_ComesFromTheExpressionThatBoundsIt()
	{
		// Arrange
		List<string> problems = [];

		// Act
		foreach ((string relative, string text) in Sources())
		{
			if (relative is "Telemetry/NetTillerTelemetryNames.cs" or "Telemetry/NetTillerTelemetryCatalog.cs")
			{
				continue;
			}

			foreach (Match match in _keyUse.Matches(text))
			{
				string key = match.Groups[1].Value;
				string value = ExpressionAt(text, match.Index + match.Length);
				if (!_allowed.TryGetValue(key, out (string Value, string[] Files) rule))
				{
					problems.Add($"{relative}: the key '{key}' is used but is not in the allow-list of this test.");
				}
				else if (!rule.Files.Contains(relative, StringComparer.Ordinal))
				{
					problems.Add($"{relative}: the key '{key}' may only be given a value in {string.Join(", ", rule.Files)}.");
				}
				else if (!Regex.IsMatch(value, rule.Value, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)))
				{
					problems.Add($"{relative}: the key '{key}' is given '{value}', which is not the bounded expression {rule.Value}.");
				}
			}
		}

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies that the unbounded attributes (host, port, session id, operation name) are set in the operation scope and nowhere else, so they can never become a tag of a metric.
	/// </summary>
	[Fact]
	public void TheUnboundedAttributes_AreSetOnlyByTheOperationScope()
	{
		// Arrange
		string[] unbounded = ["ATTRIBUTE_SERVER_ADDRESS", "ATTRIBUTE_SERVER_PORT", "ATTRIBUTE_SESSION_ID", "ATTRIBUTE_OPERATION_NAME"];

		// Act
		List<string> files =
		[
			.. Sources()
				.Where(static source => source.Relative is not ("Telemetry/NetTillerTelemetryNames.cs" or "Telemetry/NetTillerTelemetryCatalog.cs"))
				.Where(source => unbounded.Any(key => source.Text.Contains($"NetTillerTelemetryNames.{key}", StringComparison.Ordinal)))
				.Select(static source => source.Relative),
		];

		// Assert
		Assert.Equal(["Telemetry/NetTillerOperationScope.cs"], files);
	}

	/// <summary>
	/// Verifies that a span never records an exception whole and never gives its status a free description: no <c>AddException</c> (it records the message and the stack trace), and a status description is always the bounded error
	/// type.
	/// </summary>
	[Fact]
	public void Spans_NeverRecordAnExceptionWhole_AndTheStatusDescriptionIsTheBoundedErrorType()
	{
		// Arrange
		List<string> problems = [];

		// Act
		foreach ((string relative, string text) in Sources())
		{
			if (text.Contains("AddException(", StringComparison.Ordinal) || text.Contains("RecordException(", StringComparison.Ordinal))
			{
				problems.Add($"{relative}: records an exception whole.");
			}

			int at = 0;
			while ((at = text.IndexOf(".SetStatus(", at, StringComparison.Ordinal)) >= 0)
			{
				string arguments = text[(at + ".SetStatus(".Length)..];
				string second = ExpressionAt(arguments, arguments.IndexOf(',', StringComparison.Ordinal) + 1);
				if (second != "errorType")
				{
					problems.Add($"{relative}: SetStatus is given the description '{second}'.");
				}

				at += ".SetStatus(".Length;
			}
		}

		// Assert
		Assert.Empty(problems);
	}
}
