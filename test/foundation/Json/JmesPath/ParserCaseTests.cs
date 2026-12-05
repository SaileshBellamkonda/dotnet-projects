// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Runs the expression of every case file under <c>JmesPath/Cases</c> through the parser: a row that names a parse error fails with
/// it, and every other row parses.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserCaseTests
{
	/// <summary>
	/// Gets the name of every case file.
	/// </summary>
	public static TheoryData<string> Files
		=> [.. Directory.EnumerateFiles(Folder, "*.json").Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

	private static string Folder => Path.Combine(AppContext.BaseDirectory, "JmesPath", "Cases");

	[Theory]
	[MemberData(nameof(Files))]
	public void Parse_ShouldRefuseExactlyTheExpressionsThatTheCasesRefuseAtParse(string file)
	{
		using JsonDocument cases = JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder, file)));

		List<string> failures = [];
		foreach (JsonElement row in cases.RootElement.EnumerateArray())
		{
			string? expected = row.TryGetProperty("error", out JsonElement error) ? error.GetString() : null;
			string? phase = row.TryGetProperty("phase", out JsonElement value) ? value.GetString() : null;
			string? actual = null;
			try
			{
				TreeText.Parse(row.GetProperty("expression").GetString()!, Options(row));
			}
			catch (JmesPathException exception)
			{
				actual = exception.ErrorType.ToString();
			}

			// A limit that no phase names may be one of the evaluation.
			bool parses = expected is "Syntax" or "UnknownFunction" or "InvalidArity" || (expected is "LimitExceeded" && phase is "parse");
			bool either = expected is "LimitExceeded" && phase is null && actual is "LimitExceeded";
			if (!either && actual != (parses ? expected : null))
			{
				failures.Add($"{row.GetProperty("description").GetString()}: expected {expected ?? "a result"}, parse gave {actual ?? "a tree"}");
			}
		}

		Assert.Empty(failures);
	}

	private static JmesPathOptions Options(JsonElement row)
	{
		JmesPathOptions options = new();
		if (!row.TryGetProperty("options", out JsonElement limits))
		{
			return options;
		}

		foreach (JsonProperty limit in limits.EnumerateObject())
		{
			int number = limit.Value.GetInt32();
			options = limit.Name switch
			{
				nameof(JmesPathOptions.MaxExpressionLength) => options with { MaxExpressionLength = number },
				nameof(JmesPathOptions.MaxDepth) => options with { MaxDepth = number },
				nameof(JmesPathOptions.MaxDocumentDepth) => options with { MaxDocumentDepth = number },
				nameof(JmesPathOptions.MaxWork) => options with { MaxWork = number },
				_ => throw new InvalidOperationException($"There is no limit {limit.Name}."),
			};
		}

		return options;
	}
}
