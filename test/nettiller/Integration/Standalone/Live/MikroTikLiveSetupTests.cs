// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The output parser and the configuration normalizer that the MikroTik live rows read the router with, without Docker. The templates of RouterOS and the rules that drop its export header belong to the MikroTik package, so the rows take
/// both from a container that holds the MikroTik driver and its templates: the bundled templates of the engine do not hold the RouterOS ones, and a normalizer made with its public constructor does not know the rules of a driver package.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MikroTikLiveSetupTests
{
	private const string DEVICE_TYPE = "mikrotik_routeros";

	private const string EXPORT_BODY = "# system id = XXXXXXXXXXX\n#\n/interface bridge\nadd name=nt-live-tpl\n";

	/// <summary>Verifies that the parser of the rows reads the identity of the router with the RouterOS template: it parses the reply of <c>/system identity print</c> into one record that holds the name.</summary>
	[Fact]
	public void Parser_OnTheIdentityReply_ReadsTheNameOfTheRouter()
	{
		// Arrange
		const string REPLY = "  name: CHR\n";

		// Act
		ParseOutcome outcome = MikroTikLiveTests.Parser.TryParse(DEVICE_TYPE, "/system identity print", REPLY, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal("CHR", Assert.Single(outcome.Records).Values["name"]);
	}

	/// <summary>Verifies that the normalizer of the rows drops the date header of an export and keeps the system id line and the configuration that follow it.</summary>
	[Fact]
	public void Normalizer_OnAnExport_DropsTheDateHeaderAndKeepsTheRest()
	{
		// Arrange
		const string EXPORT = "# 2026-10-31 15:32:47 by RouterOS 7.23.8\n" + EXPORT_BODY;

		// Act
		string normalized = MikroTikLiveTests.Normalizer.Normalize(EXPORT, DEVICE_TYPE);

		// Assert
		Assert.DoesNotContain("by RouterOS", normalized, StringComparison.Ordinal);
		Assert.Contains("# system id = XXXXXXXXXXX", normalized, StringComparison.Ordinal);
		Assert.Contains("add name=nt-live-tpl", normalized, StringComparison.Ordinal);
	}

	/// <summary>Verifies that two exports whose headers differ in the time are equal once normalized, which is what the export row asserts for two reads a second apart.</summary>
	[Fact]
	public void Normalizer_OnTwoExportsWithDifferentHeaders_MakesThemEqual()
	{
		// Arrange
		const string FIRST = "# 2026-10-31 15:32:47 by RouterOS 7.23.8\n" + EXPORT_BODY;
		const string SECOND = "# 2026-10-31 15:32:48 by RouterOS 7.23.8\n" + EXPORT_BODY;

		// Act
		string first = MikroTikLiveTests.Normalizer.Normalize(FIRST, DEVICE_TYPE);
		string second = MikroTikLiveTests.Normalizer.Normalize(SECOND, DEVICE_TYPE);

		// Assert
		Assert.Equal(first, second);
	}
}
