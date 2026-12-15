// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.NetTiller.Drivers;

/// <summary>
/// Measures the patterns of one Cisco IOS session: what a new session pays to build them, and what they cost on a reply of the sizes that recordings have.
/// </summary>
/// <remarks>The replies are written by <see cref="SyntheticText"/>, not taken from a recording.</remarks>
[MemoryDiagnoser]
[ShortRunJob]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "BenchmarkDotNet runs public classes only: it generates a program that references them.")]
public class SessionPatternBenchmarks
{
	private IReadOnlyList<PatternEntry> _entries = [];

	private Regex[] _expressions = [];

	private int[] _places = [];

	private string _median = string.Empty;

	private string _large = string.Empty;

	private string _largest = string.Empty;

	/// <summary>Gets or sets the name of the engine that builds the expressions.</summary>
	[Params(nameof(Engine.Generated), nameof(Engine.NonBacktracking), nameof(Engine.Interpreted))]
	public string Way { get; set; } = nameof(Engine.Generated);

	/// <summary>Builds the replies and the expressions.</summary>
	[GlobalSetup]
	public void Setup()
	{
		_entries = BuiltInPatterns.Of(typeof(Cisco.CiscoDriverExtensions).Assembly, "GoldBull.NetTiller.Drivers.Cisco.CiscoIosPlatform", "Descriptor");
		List<(string, RegexOptions)> generated = [.. GeneratedPatterns.All.Select(Engines.KeyOf)];
		_places = [.. _entries.Select(entry => generated.IndexOf(entry.Key))];
		_expressions = Build();
		_median = SyntheticText.Reply(SyntheticText.MEDIAN);
		_large = SyntheticText.Reply(SyntheticText.LARGE);
		_largest = SyntheticText.Reply(SyntheticText.LARGEST);
	}

	/// <summary>Builds the expressions of one session.</summary>
	/// <returns>The expressions.</returns>
	[Benchmark]
	public object NewSession() => Build();

	/// <summary>Matches every expression against a reply of the median recorded size.</summary>
	/// <returns>The number of matches.</returns>
	[Benchmark]
	public int Reply600() => Count(_median);

	/// <summary>Matches every expression against a reply that nine recordings in ten are shorter than.</summary>
	/// <returns>The number of matches.</returns>
	[Benchmark]
	public int Reply2K() => Count(_large);

	/// <summary>Matches every expression against a reply of the largest recorded size.</summary>
	/// <returns>The number of matches.</returns>
	[Benchmark]
	public int Reply93K() => Count(_largest);

	private Regex[] Build()
	{
		Engine engine = Enum.Parse<Engine>(Way);
		Regex[] built = new Regex[_entries.Count];
		for (int index = 0; index < built.Length; index++)
		{
			built[index] = engine == Engine.Generated ? GeneratedPatterns.All[_places[index]]() : Engines.Create(engine, _entries[index].Pattern, _entries[index].Options);
		}

		return built;
	}

	private int Count(string text)
	{
		int count = 0;
		foreach (Regex expression in _expressions)
		{
			count += expression.Count(text);
		}

		return count;
	}
}
