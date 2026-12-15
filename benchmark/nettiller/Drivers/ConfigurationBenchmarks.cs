// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.NetTiller.Core.Configuration;

namespace GoldBull.NetTiller.Drivers;

/// <summary>
/// Measures the redaction rules, gated by their words as the redactor gates them, over a configuration of 4 Mi characters.
/// </summary>
/// <remarks>The configuration is written by <see cref="SyntheticText"/>, not taken from a recording.</remarks>
[MemoryDiagnoser]
[ShortRunJob]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "BenchmarkDotNet runs public classes only: it generates a program that references them.")]
public class ConfigurationBenchmarks
{
	private (string[] Gates, Regex Expression)[] _rules = [];

	private string[] _lines = [];

	private string _configuration = string.Empty;

	/// <summary>Gets or sets the name of the engine that builds the expressions.</summary>
	[Params(nameof(Engine.Generated), nameof(Engine.NonBacktracking), nameof(Engine.Interpreted))]
	public string Way { get; set; } = nameof(Engine.Generated);

	/// <summary>Builds the configuration and the rules.</summary>
	[GlobalSetup]
	public void Setup()
	{
		Engine engine = Enum.Parse<Engine>(Way);
		_rules = [.. BuiltInPatterns.RedactionRules().Select(rule => (rule.Gates, Engines.Create(engine, rule.Pattern, rule.Options)))];
		_configuration = SyntheticText.Configuration(SyntheticText.CONFIGURATION);
		_lines = _configuration.Split('\n');
	}

	/// <summary>Matches the rules against every line that holds one of their gate words.</summary>
	/// <returns>The number of matches.</returns>
	[Benchmark]
	public int Rules()
	{
		int count = 0;
		foreach (string line in _lines)
		{
			foreach ((string[] gates, Regex expression) in _rules)
			{
				if (Array.Exists(gates, gate => line.Contains(gate, StringComparison.OrdinalIgnoreCase)))
				{
					count += expression.Count(line);
				}
			}
		}

		return count;
	}

	/// <summary>Redacts the configuration as the library does today, for scale; the engine parameter does not change it.</summary>
	/// <returns>The redacted text.</returns>
	[Benchmark]
	public string Redactor() => ConfigRedactor.Redact(_configuration);
}
