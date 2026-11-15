// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of the catalogue of the instruments that the guards of the package put on the meter of NetTiller: every name, unit, tag key and description is pinned as a literal, the tags are the outcome only with five fixed values, an instrument is created from its declaration and
/// from nowhere else, and no source of the package names an instrument outside the declaration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ResilienceInstrumentsTests
{
	/// <summary>The instruments as they are pinned: the name, the unit, the tag keys and the description, in the order of the guards. A dashboard or an alert rule reads them, so none is edited in place; a new one is added here.</summary>
	private static readonly (string Name, string Unit, string[] TagKeys, string Description)[] _pinned =
	[
		("nettiller.ratelimit.rejected", "{attempt}", [], "The attempts to connect to a device that the token bucket refused."),
		("nettiller.circuit.transitions", "{transition}", ["outcome"], "The transitions of the circuits of the circuit breaker: opened, half opened or closed."),
		("nettiller.circuit.overflows", "{device}", ["outcome"], "The devices that failed to connect and met a full table of the circuit breaker: an idle circuit was replaced, or the device was not tracked."),
		("nettiller.lockout.locks", "{lock}", [], "The times a pair of a device and credentials reached the refusal limit of the lockout guard and was locked for the cooldown."),
		("nettiller.lockout.refusals", "{attempt}", [], "The attempts to connect to a device that the lockout guard refused because the pair of the device and its credentials was locked."),
		("nettiller.lockout.overflows", "{pair}", ["outcome"], "The pairs of a device and credentials that were refused by the device and met a full table of the lockout guard: an idle entry was replaced, or the pair was not counted."),
	];

	/// <summary>
	/// Verifies that the catalogue holds exactly the six pinned instruments, in order, with their units, tag keys and descriptions.
	/// </summary>
	[Fact]
	public void All_AreExactlyTheSixPinnedInstruments()
	{
		// Act
		(string Name, string Unit, string[] TagKeys, string Description)[] actual = [.. ResilienceInstruments.All.Select(static instrument => (instrument.Name, instrument.Unit, instrument.TagKeys.ToArray(), instrument.Description))];

		// Assert
		Assert.Equal(_pinned.Length, actual.Length);
		for (int index = 0; index < _pinned.Length; index++)
		{
			Assert.Equal(_pinned[index].Name, actual[index].Name);
			Assert.Equal(_pinned[index].Unit, actual[index].Unit);
			Assert.Equal(_pinned[index].TagKeys, actual[index].TagKeys);
			Assert.Equal(_pinned[index].Description, actual[index].Description);
		}
	}

	/// <summary>
	/// Verifies that the named members of the catalogue are the instruments of the list and that the list has no other: each guard reads its instrument from the member that this test pins.
	/// </summary>
	[Fact]
	public void TheNamedInstruments_AreTheOnesOfTheList_InTheOrderOfTheGuards()
	{
		// Act
		string[] names =
		[
			ResilienceInstruments.RateLimitRejected.Name,
			ResilienceInstruments.CircuitTransitions.Name,
			ResilienceInstruments.CircuitOverflows.Name,
			ResilienceInstruments.LockoutLocks.Name,
			ResilienceInstruments.LockoutRefusals.Name,
			ResilienceInstruments.LockoutOverflows.Name,
		];

		// Assert
		Assert.Equal(names, ResilienceInstruments.All.Select(static instrument => instrument.Name).ToArray());
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// Verifies the shape of every name (<c>nettiller.area.noun</c>) and of every unit (a UCUM annotation in braces), as the instruments of the engine have them.
	/// </summary>
	[Fact]
	public void NamesAndUnits_FollowTheShapeOfTheInstrumentsOfTheEngine()
	{
		// Act and Assert
		Assert.All(ResilienceInstruments.All, instrument =>
		{
			Assert.Matches(@"^nettiller\.[a-z]+\.[a-z]+$", instrument.Name);
			Assert.Matches(@"^\{[a-z]+\}$", instrument.Unit);
			Assert.False(string.IsNullOrWhiteSpace(instrument.Description));
		});
	}

	/// <summary>
	/// Verifies that the only tag key that an instrument of the package carries is the outcome, that the key is the literal <c>outcome</c>, and that only the three instruments that the pin names carry it: no instrument is tagged with a device, a device type or a state.
	/// </summary>
	[Fact]
	public void TheOnlyTagKey_IsTheOutcome_OnThreeInstruments()
	{
		// Act
		string[] tagged = [.. ResilienceInstruments.All.Where(static instrument => instrument.TagKeys.Count > 0).Select(static instrument => instrument.Name)];
		string[] keys = [.. ResilienceInstruments.All.SelectMany(static instrument => instrument.TagKeys).Distinct(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["nettiller.circuit.transitions", "nettiller.circuit.overflows", "nettiller.lockout.overflows"], tagged);
		Assert.Equal(["outcome"], keys);
		Assert.Equal("outcome", NetTillerTelemetryNames.TAG_OUTCOME);
	}

	/// <summary>
	/// Verifies the five values of the outcome as literals, and that each tag is the key <c>outcome</c> with its own value and nothing else.
	/// </summary>
	[Fact]
	public void TheOutcomeValues_AreTheFiveLiterals_AndEachTagCarriesOneOfThem()
	{
		// Act
		(string Key, object? Value)[] tags =
		[
			(ResilienceInstruments.OpenedTag.Key, ResilienceInstruments.OpenedTag.Value),
			(ResilienceInstruments.HalfOpenedTag.Key, ResilienceInstruments.HalfOpenedTag.Value),
			(ResilienceInstruments.ClosedTag.Key, ResilienceInstruments.ClosedTag.Value),
			(ResilienceInstruments.ReplacedTag.Key, ResilienceInstruments.ReplacedTag.Value),
			(ResilienceInstruments.UntrackedTag.Key, ResilienceInstruments.UntrackedTag.Value),
		];

		// Assert
		Assert.Equal([("outcome", (object?)"opened"), ("outcome", "half_opened"), ("outcome", "closed"), ("outcome", "replaced"), ("outcome", "untracked")], tags);
		Assert.Equal<string>(["opened", "half_opened", "closed", "replaced", "untracked"], [ResilienceInstruments.OUTCOME_OPENED, ResilienceInstruments.OUTCOME_HALF_OPENED, ResilienceInstruments.OUTCOME_CLOSED, ResilienceInstruments.OUTCOME_REPLACED, ResilienceInstruments.OUTCOME_UNTRACKED]);
	}

	/// <summary>
	/// Verifies that every declaration creates a counter of longs on the meter it is given, with the name, the unit and the description that the declaration holds, as a listener sees it.
	/// </summary>
	[Fact]
	public void CreateCounter_MakesACounterOfLongs_WithTheDeclaredNameUnitAndDescription()
	{
		// Arrange
		using Meter meter = new("test.instruments");
		List<(string Name, string? Unit, string? Description, string Kind)> seen = [];
		using MeterListener listener = new();
		listener.InstrumentPublished = (instrument, _) =>
		{
			if (ReferenceEquals(instrument.Meter, meter))
			{
				seen.Add((instrument.Name, instrument.Unit, instrument.Description, instrument.GetType().Name));
			}
		};
		listener.Start();

		// Act
		foreach (InstrumentInfo instrument in ResilienceInstruments.All)
		{
			_ = instrument.CreateCounter(meter);
		}

		// Assert
		Assert.Equal(_pinned.Select(static pinned => (pinned.Name, (string?)pinned.Unit, (string?)pinned.Description, "Counter`1")).ToArray(), seen.ToArray());
	}

	/// <summary>
	/// Verifies that creating a counter without a meter names the argument.
	/// </summary>
	[Fact]
	public void CreateCounter_WithoutAMeter_Throws()
	{
		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => ResilienceInstruments.RateLimitRejected.CreateCounter(null!));

		// Assert
		Assert.Equal("meter", failure.ParamName);
	}

	/// <summary>
	/// Verifies that the declaration is the only place that creates a counter and the only place that writes the name of an instrument: one call of <c>CreateCounter</c> in the whole package, in the file of the record, and the string literal of an instrument name only in the file of the catalogue.
	/// </summary>
	[Fact]
	public void NoSourceOfThePackage_CreatesACounterOrNamesAnInstrument_OutsideTheDeclaration()
	{
		// Arrange
		(string Relative, string Text)[] sources = [.. ResilienceSources.Of("Resilience")];

		// Act
		string[] creators = [.. sources.SelectMany(static source => Regex.Matches(source.Text, @"\.CreateCounter<", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)).Select(_ => source.Relative))];
		string[] namers = [.. sources.Where(static source => source.Text.Contains("\"nettiller.", StringComparison.Ordinal)).Select(static source => source.Relative)];
		string[] otherInstruments = [.. sources.Where(static source => Regex.IsMatch(source.Text, @"Create(UpDownCounter|Histogram|ObservableCounter|ObservableGauge|ObservableUpDownCounter|Gauge)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2))).Select(static source => source.Relative)];

		// Assert
		Assert.Equal(["InstrumentInfo.cs"], creators);
		Assert.Equal(["ResilienceInstruments.cs"], namers);
		Assert.Empty(otherInstruments);
	}
}
