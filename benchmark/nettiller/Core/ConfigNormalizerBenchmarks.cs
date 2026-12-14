// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Measures the volatile-line patterns that run over every line of a configuration that is read from a device.
/// </summary>
/// <remarks>
/// The input is written here, not taken from a recording.
/// </remarks>
[MemoryDiagnoser]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "BenchmarkDotNet runs public classes only: it generates a program that references them.")]
public class ConfigNormalizerBenchmarks
{
	private readonly ConfigNormalizer _normalizer = new();

	private string _configuration = string.Empty;

	/// <summary>Gets or sets the number of interface blocks of the configuration.</summary>
	[Params(100, 10_000)]
	public int Blocks { get; set; }

	/// <summary>Builds the configuration that is normalized.</summary>
	[GlobalSetup]
	public void Setup()
	{
		StringBuilder builder = new("! Uptime is 4 weeks, 2 days\n");
		for (int block = 0; block < Blocks; block++)
		{
			builder.Append(CultureInfo.InvariantCulture, $"interface Ethernet{block}\n description uplink {block}\n no shutdown\n!\n");
		}

		_configuration = builder.ToString();
	}

	/// <summary>Normalizes the whole configuration.</summary>
	/// <returns>The normalized text.</returns>
	[Benchmark]
	public string Normalize() => _normalizer.Normalize(_configuration);
}
