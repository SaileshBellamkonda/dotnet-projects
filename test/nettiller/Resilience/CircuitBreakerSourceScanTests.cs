// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// A scan of the sources of the circuit breaker for the calls that give a tag or an attribute a value: the breaker gives none, so the state of a device is never a dimension of a metric or a span. It is the rule that the tag scans of NetTiller.Core and of the
/// package (<see cref="ConnectRetryTagSourceScanTests"/>) hold, in the one form that a folder of the package can hold alone.
/// </summary>
/// <remarks>
/// The scan reads text, so it judges the presence of a call and not the flow of data. It bans only the calls that give a tag a value, not the names of the telemetry, so a later instrument or log of the breaker is not blocked by it: the key and the value of a tag are judged by the scan of the tags of the package, which reads every source of the package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CircuitBreakerSourceScanTests
{
	/// <summary>The calls that give a tag or an attribute a value, which a source of the breaker must not make, as literals.</summary>
	private static readonly string[] _forbidden =
	[
		"SetTag",
		"AddTag",
		"ActivityTagsCollection",
		"KeyValuePair<string, object?>",
		"Activity.Current",
	];

	private static IEnumerable<(string Name, string Text)> Sources() =>
		SourceTree.ProductFiles(Path.Combine(ResilienceSources.Root, "src", "nettiller", "Resilience", "CircuitBreaker")).Select(static path => (Path.GetFileName(path), File.ReadAllText(path)));

	private static string[] Offences(string text) => [.. _forbidden.Where(name => text.Contains(name, StringComparison.Ordinal))];

	/// <summary>
	/// Verifies that the scan sees the sources it is meant to judge: it finds the file of the guard, so a path that no longer leads to the folder of the breaker is not a scan of nothing.
	/// </summary>
	[Fact]
	public void Scan_FindsTheGuard()
	{
		// Arrange and Act
		string[] names = [.. Sources().Select(static source => source.Name)];

		// Assert
		Assert.Contains("CircuitBreakerGuard.cs", names);
	}

	/// <summary>
	/// Verifies that no source of the breaker gives a tag or an attribute a value.
	/// </summary>
	[Fact]
	public void TheSources_GiveNoTagAndNoAttributeAValue()
	{
		// Arrange and Act
		string[] offenders = [.. Sources().Select(static source => (source.Name, Found: Offences(source.Text))).Where(static source => source.Found.Length > 0).Select(static source => $"{source.Name}: {string.Join(", ", source.Found)}")];

		// Assert
		Assert.Empty(offenders);
	}

	/// <summary>
	/// Verifies, as a control of the rule above, that a source that gives a tag the state of a device is found, and that a source that only names the telemetry is not.
	/// </summary>
	[Fact]
	public void TheRule_FindsASourceThatTagsTheStateOfADevice()
	{
		// Arrange
		const string tagging = "telemetry.Counter.Add(1, new KeyValuePair<string, object?>(\"state\", circuit.State));";
		const string naming = "telemetry.Counter.Add(1, outcomeTag); // NetTillerTelemetryNames, ILogger and Meter are the telemetry task's business";

		// Act
		string[] found = Offences(tagging);

		// Assert
		Assert.Equal(["KeyValuePair<string, object?>"], found);
		Assert.Empty(Offences(naming));
	}
}
