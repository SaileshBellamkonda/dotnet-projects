// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the endpoint hints are experimental

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Tests of the data that a platform states about the other protocols its devices speak (<see cref="EndpointHintsExtension"/>): the limits that <see cref="PlatformDescriptor.Validate"/> holds it to, and that it is compared by
/// content, as two packages that attach the same hints must not be in conflict.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EndpointHintsExtensionTests
{
	private const string PATH = "Extensions[endpoint-hints].Hints";

	private static EndpointHint Hint(string protocol = "acme-api", int? port = 8443, params (string Key, string Value)[] settings) =>
		new() { Protocol = protocol, Port = port, Settings = settings.ToDictionary(static item => item.Key, static item => item.Value, StringComparer.Ordinal) };

	private static IReadOnlyList<PlatformViolation> Validate(params EndpointHint[] hints) =>
		new PlatformDescriptor { Name = "acme_os" }.WithExtension(new EndpointHintsExtension { Hints = hints }).Validate();

	/// <summary>
	/// Verifies that hints within the limits validate clean and are read back from the descriptor by their type.
	/// </summary>
	[Fact]
	public void Validate_WithHintsWithinTheLimits_ReportsNothing()
	{
		// Arrange
		(string, string)[] settings = [.. Enumerable.Range(0, 16).Select(static index => (index.ToString("D64", CultureInfo.InvariantCulture), new string('v', 64)))];
		EndpointHint[] hints = [.. Enumerable.Range(2, 14).Select(static index => Hint($"p{index}")), Hint(new string('p', 32), 65535, settings), Hint("p1", 1), Hint("p0", port: null)];
		PlatformDescriptor descriptor = new PlatformDescriptor { Name = "acme_os" }.WithExtension(new EndpointHintsExtension { Hints = [.. hints.Take(16)] });

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();
		bool found = descriptor.TryGetExtension(EndpointHintsExtension.KEY, out EndpointHintsExtension? read);

		// Assert
		Assert.Empty(violations);
		Assert.True(found);
		Assert.Equal("endpoint-hints", read!.Key);
		Assert.Equal(16, read.Hints.Count);
	}

	/// <summary>
	/// Verifies that a protocol that is not a protocol key is reported, without the text of it.
	/// </summary>
	/// <param name="protocol">The protocol.</param>
	[Theory]
	[InlineData("")]
	[InlineData("Acme")]
	[InlineData("acme_api")]
	[InlineData("1acme")]
	[InlineData("acme api")]
	[InlineData("abcdefghijklmnopqrstuvwxyz0123456")]
	[InlineData(null)]
	public void Validate_WithAProtocolThatIsNoKey_ReportsIt(string? protocol)
	{
		// Act
		PlatformViolation violation = Assert.Single(Validate(Hint(protocol!)));

		// Assert
		Assert.Equal(PATH + "[0].Protocol", violation.Path);
		Assert.Equal("A protocol is 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter.", violation.Message);
	}

	/// <summary>
	/// Verifies that a port outside 1 to 65535 is reported.
	/// </summary>
	/// <param name="port">The port.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(65536)]
	public void Validate_WithAPortOutsideTheRange_ReportsIt(int port)
	{
		// Act
		PlatformViolation violation = Assert.Single(Validate(Hint(port: port)));

		// Assert
		Assert.Equal(PATH + "[0].Port", violation.Path);
		Assert.Equal("A port is 1 to 65535.", violation.Message);
	}

	/// <summary>
	/// Verifies that more than 16 hints are reported.
	/// </summary>
	[Fact]
	public void Validate_WithMoreThanSixteenHints_ReportsIt()
	{
		// Act
		PlatformViolation violation = Assert.Single(Validate([.. Enumerable.Range(0, 17).Select(static index => Hint($"p{index}"))]));

		// Assert
		Assert.Equal(PATH, violation.Path);
		Assert.Equal("A platform states at most 16 endpoint hints.", violation.Message);
	}

	/// <summary>
	/// Verifies that a second hint for one protocol is reported.
	/// </summary>
	[Fact]
	public void Validate_WithTwoHintsForOneProtocol_ReportsTheSecond()
	{
		// Act
		PlatformViolation violation = Assert.Single(Validate(Hint(), Hint("other"), Hint(port: 9443)));

		// Assert
		Assert.Equal(PATH + "[2].Protocol", violation.Path);
		Assert.Equal("A protocol has one hint.", violation.Message);
	}

	/// <summary>
	/// Verifies that more than 16 settings, and a setting whose name or value is blank, missing or longer than 64 characters, are reported, without the text of them.
	/// </summary>
	/// <param name="count">The number of settings.</param>
	/// <param name="nameLength">The length of the name of the first setting.</param>
	/// <param name="valueLength">The length of its value.</param>
	[Theory]
	[InlineData(17, 3, 3)]
	[InlineData(1, 65, 3)]
	[InlineData(1, 3, 65)]
	[InlineData(1, 0, 3)]
	public void Validate_WithSettingsOutsideTheLimits_ReportsIt(int count, int nameLength, int valueLength)
	{
		// Arrange
		(string, string)[] settings = [.. Enumerable.Range(0, count).Select(index => index == 0 ? (new string('n', nameLength), new string('v', valueLength)) : ($"s{index}", "v"))];

		// Act
		PlatformViolation violation = Assert.Single(Validate(Hint(settings: settings)));

		// Assert
		Assert.Equal(PATH + "[0].Settings", violation.Path);
		Assert.Equal("A hint has at most 16 settings, each with a name of 1 to 64 characters and a value of at most 64.", violation.Message);
	}

	/// <summary>
	/// Verifies that a missing hint and a missing value are reported instead of thrown.
	/// </summary>
	[Fact]
	public void Validate_WithAMissingHintOrValue_ReportsIt()
	{
		// Act
		IReadOnlyList<PlatformViolation> violations = Validate(null!, Hint(settings: ("name", null!)));

		// Assert
		Assert.Equal([PATH + "[0]", PATH + "[1].Settings"], violations.Select(static violation => violation.Path));
	}

	/// <summary>
	/// Verifies that the hints and their settings are copied, so a list that the caller changes later does not change a description that was validated.
	/// </summary>
	[Fact]
	public void TheHintsAndTheSettings_AreCopied()
	{
		// Arrange
		Dictionary<string, string> settings = new(StringComparer.Ordinal) { ["encoding"] = "xml" };
		List<EndpointHint> hints = [new() { Protocol = "acme-api", Settings = settings }];
		EndpointHintsExtension extension = new() { Hints = hints };

		// Act
		settings["encoding"] = "json";
		hints.Clear();

		// Assert
		Assert.Equal("xml", Assert.Single(extension.Hints).Settings["encoding"]);
	}

	/// <summary>
	/// Verifies that two extensions with the same hints are equal, and that any difference tells them apart.
	/// </summary>
	[Fact]
	public void TwoExtensions_AreComparedByContent()
	{
		// Arrange
		EndpointHintsExtension extension = new() { Hints = [Hint(settings: [("a", "1"), ("b", "2")])] };
		EndpointHintsExtension same = new() { Hints = [Hint(settings: [("b", "2"), ("a", "1")])] };
		EndpointHintsExtension[] others =
		[
			new() { Hints = [Hint("other", settings: [("a", "1"), ("b", "2")])] },
			new() { Hints = [Hint(port: null, settings: [("a", "1"), ("b", "2")])] },
			new() { Hints = [Hint(settings: [("a", "1"), ("b", "3")])] },
			new() { Hints = [Hint(settings: [("a", "1")])] },
			new() { Hints = [] },
		];

		// Act & Assert
		Assert.Equal(extension, same);
		Assert.Equal(extension.GetHashCode(), same.GetHashCode());
		Assert.All(others, other => Assert.NotEqual(extension, other));
	}
}
