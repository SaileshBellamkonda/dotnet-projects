// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Conformance;

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of the lookup by platform and command over the default templates of the umbrella package (the packs of the vendors; the engine holds no template of its own): records with the right placement of scalars and lists, the commands
/// that the catalog completes, and the platforms and commands that have no entry, among them the platforms of the device types that fall back to other templates.
/// </summary>
/// <param name="conformance">The parser over the default templates of the umbrella package, shared by the cases of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserLookupTests(ConformanceParser conformance) : IClassFixture<ConformanceParser>
{
	/// <summary>The output of <c>show hostname</c> of an Arista EOS switch, the recorded sample of the fixture of the template <c>arista_eos_show_hostname</c>: the prompt with the command, then the host name and the fully qualified name.</summary>
	private const string EOS_SHOW_HOSTNAME = "eos-spine1#show hostname\nHostname: spine1\nFQDN:     spine1.company.com\n";

	/// <summary>The scalar and the list fields of <c>cisco_ios</c> <c>show version</c> are placed in their own maps, under lower-case keys.</summary>
	[Fact]
	public void TryParse_CiscoIosShowVersion_PlacesScalarsAndListsInTheirOwnMaps()
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse(BundleSamples.PLATFORM, BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Null(outcome.Error);
		ParsedRecord record = Assert.Single(outcome.Records);
		Assert.Equal("15.2(4)E7", record.Values["version"]);
		Assert.Equal("edge-sw-01", record.Values["hostname"]);
		Assert.Equal(["FOC1234X0AB"], record.ListValues["serial"]);
		Assert.Equal(["00:1A:2B:3C:4D:5E"], record.ListValues["mac_address"]);
		Assert.Equal(["WS-C2960X-48FPD-L"], record.ListValues["hardware"]);
		Assert.Equal(["hardware", "mac_address", "serial"], record.ListValues.Keys.Order(StringComparer.Ordinal));
		Assert.Empty(record.Values.Keys.Intersect(record.ListValues.Keys, StringComparer.Ordinal));
	}

	/// <summary>A scalar field that the output does not have is the empty text, and every key is lower case.</summary>
	[Fact]
	public void TryParse_CiscoIosShowVersion_GivesTheEmptyTextForAnAbsentValueAndOnlyLowerCaseKeys()
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse(BundleSamples.PLATFORM, BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		ParsedRecord record = Assert.Single(outcome.Records);
		Assert.Equal(string.Empty, record.Values["restarted"]);
		Assert.Equal(string.Empty, record.Values["uptime_years"]);
		Assert.All(record.Values.Keys.Concat(record.ListValues.Keys), static key => Assert.DoesNotContain(key, static character => char.IsUpper(character)));
		Assert.Equal(18, record.Values.Count + record.ListValues.Count);
	}

	/// <summary>
	/// A list field of the Cisco pack holds one item per capture: <c>show ip interface</c> lists the primary and the secondary address of an interface in
	/// order, with the prefix lengths in the same order, and an interface without a helper has an empty list.
	/// </summary>
	[Fact]
	public void TryParse_CiscoIosShowIpInterface_HoldsTheListsOfEachInterface()
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse(BundleSamples.PLATFORM, BundleSamples.INTERFACE_COMMAND, BundleSamples.SHOW_IP_INTERFACE, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
		ParsedRecord first = outcome.Records[0];
		Assert.Equal("GigabitEthernet0/1", first.Values["interface"]);
		Assert.Equal("up", first.Values["link_status"]);
		Assert.Equal("1500", first.Values["mtu"]);
		Assert.Equal(["10.1.1.1", "10.2.2.1"], first.ListValues["ip_address"]);
		Assert.Equal(["24", "24"], first.ListValues["prefix_length"]);
		Assert.Empty(first.ListValues["ip_helper"]);
		ParsedRecord second = outcome.Records[1];
		Assert.Equal("Loopback0", second.Values["interface"]);
		Assert.Equal(["192.0.2.1"], second.ListValues["ip_address"]);
		Assert.Equal(string.Empty, second.Values["mtu"]);
	}

	/// <summary>The catalog completes a command: the abbreviated form and a form with more words reach the same templates as the full command.</summary>
	[Theory]
	[InlineData("sh ver")]
	[InlineData("show version brief")]
	[InlineData("sho versi")]
	public void TryParse_CompletedOrExtendedCommand_ReachesTheSameTemplates(string command)
	{
		// Arrange
		string expected = OutcomeSnapshot.Of(conformance.Parser.TryParse(BundleSamples.PLATFORM, BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken));

		// Act
		ParseOutcome outcome = conformance.Parser.TryParse(BundleSamples.PLATFORM, command, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(expected, OutcomeSnapshot.Of(outcome));
	}

	/// <summary>A platform that has no entry is <see cref="ParseStatus.TemplateNotFound"/> with no records.</summary>
	[Fact]
	public void TryParse_UnknownPlatform_IsTemplateNotFound()
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse("no_such_platform", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.NotNull(outcome.Error);
	}

	/// <summary>A command that has no entry on a known platform is <see cref="ParseStatus.TemplateNotFound"/>.</summary>
	[Fact]
	public void TryParse_UnknownCommandOnAKnownPlatform_IsTemplateNotFound()
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse(BundleSamples.PLATFORM, "show no-such-command", BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(outcome.Records);
	}

	/// <summary>The platform and the command are matched as written: a platform in upper case has no entry.</summary>
	[Fact]
	public void TryParse_PlatformInUpperCase_IsTemplateNotFound()
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse("CISCO_IOS", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>
	/// The templates have no entry for a <c>cisco_xe</c> platform (the pack of the Cisco package has them for <c>cisco_ios</c> only), and the parser looks a platform up as it is written: it knows nothing of the platforms a device type falls back to, which NetTiller asks one after
	/// the other (the session, the structured chain, the workflow steps and the activities).
	/// </summary>
	[Fact]
	public void TryParse_CiscoXePlatform_IsLookedUpAsWrittenAndNeverRetried()
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse("cisco_xe", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome ios = conformance.Parser.TryParse(BundleSamples.PLATFORM, BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.Equal(ParseStatus.Parsed, ios.Status);
	}

	/// <summary>The platforms of the fallbacks are plain names for the parser: the platform of the IOS-based wireless controller and the one of VRPv8 have no entry and are not retried.</summary>
	/// <param name="platform">The platform name.</param>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData("cisco_ioswlc", "show version")]
	[InlineData("huawei_vrpv8", "display version")]
	[InlineData("CISCO_XE", "show version")]
	public void TryParse_PlatformOfADeviceTypeWithFallbacks_IsTemplateNotFound(string platform, string command)
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse(platform, command, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>The templates of VRP are the pack of the Huawei package: the parser of the container, which holds the packs of the vendors, finds a template for <c>huawei_vrp</c>.</summary>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData("display version")]
	[InlineData("display vlan")]
	public void TryParse_HuaweiVrp_IsServedByThePackOfTheVendor(string command)
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse("huawei_vrp", command, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.NotEqual(ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>The templates of Linux hosts are the pack of the Linux package: the parser of the container, which holds the packs of the vendors, finds a template for <c>linux</c>.</summary>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData("pveversion")]
	[InlineData("ip link show")]
	[InlineData("arp -a")]
	public void TryParse_Linux_IsServedByThePackOfTheVendor(string command)
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse("linux", command, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.NotEqual(ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>The templates of VyOS are the pack of the Vyos package: the parser of the container, which holds the packs of the vendors, finds a template for each of the three names <c>vyos</c>, <c>vyatta_vyos</c> and <c>brocade_vyos</c>.</summary>
	/// <param name="platform">The name of the platform.</param>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData("vyos", "show arp")]
	[InlineData("vyos", "show interfaces")]
	[InlineData("vyos", "show ip bgp summary")]
	[InlineData("vyatta_vyos", "show arp")]
	[InlineData("vyatta_vyos", "show interfaces")]
	[InlineData("vyatta_vyos", "show ip bgp summary")]
	[InlineData("brocade_vyos", "show arp")]
	[InlineData("brocade_vyos", "show interfaces")]
	[InlineData("brocade_vyos", "show ip bgp summary")]
	public void TryParse_Vyos_IsServedByThePackOfTheVendor(string platform, string command)
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse(platform, command, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.NotEqual(ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>The templates of EOS are the pack of the Arista package: the parser of the container, which holds the packs of the vendors, parses the recorded output of <c>show hostname</c> with the template of the pack and returns its record.</summary>
	/// <param name="command">The command, in full and abbreviated as the catalog of the pack accepts it.</param>
	[Theory]
	[InlineData("show hostname")]
	[InlineData("sh hostn")]
	public void TryParse_AristaEos_IsServedByThePackOfTheVendor(string command)
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse("arista_eos", command, EOS_SHOW_HOSTNAME, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Null(outcome.Error);
		ParsedRecord record = Assert.Single(outcome.Records);
		Assert.Equal("spine1", record.Values["hostname"]);
		Assert.Equal("spine1.company.com", record.Values["fqdn"]);
	}

	/// <summary>The templates of the four Cisco platforms are the packs of the Cisco package: the parser of the container, which holds the packs of the vendors, finds a template for each platform.</summary>
	/// <param name="platform">The template platform.</param>
	[Theory]
	[InlineData("cisco_asa")]
	[InlineData("cisco_ios")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_xr")]
	public void TryParse_CiscoPlatform_IsServedByThePackOfTheVendor(string platform)
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse(platform, BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.NotEqual(ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>A platform that is not the one of an entry finds nothing, whatever its name contains.</summary>
	[Fact]
	public void TryParse_UnknownPlatform_IsNotRetriedWithTheCiscoIosTemplates()
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse("no_such_platform", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>A named template is looked up by its name only: the platform has no say.</summary>
	[Fact]
	public void TryParse_UnknownNamedTemplateOnCiscoXe_IsNotRetried()
	{
		// Arrange & Act
		ParseOutcome outcome = conformance.Parser.TryParse("cisco_xe", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION, templateName: "no_such_template", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>Output that the <c>cisco_ios</c> template cannot use is a failure, not a missing template; the <c>cisco_xe</c> platform has no entry and stays a missing template.</summary>
	[Fact]
	public void TryParse_UnusableOutput_IsFailedForCiscoIosAndNotFoundForCiscoXe()
	{
		// Arrange & Act
		ParseOutcome ios = conformance.Parser.TryParse(BundleSamples.PLATFORM, BundleSamples.VERSION_COMMAND, string.Empty, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome xe = conformance.Parser.TryParse("cisco_xe", BundleSamples.VERSION_COMMAND, string.Empty, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, ios.Status);
		Assert.Empty(ios.Records);
		Assert.Equal(ParseStatus.TemplateNotFound, xe.Status);
	}

	/// <summary>The templates of the packs are shared by every call: two parses of the same output give equal records.</summary>
	[Fact]
	public void TryParse_SameOutputTwice_GivesEqualRecords()
	{
		// Arrange & Act
		ParseOutcome first = conformance.Parser.TryParse(BundleSamples.PLATFORM, BundleSamples.INTERFACE_COMMAND, BundleSamples.SHOW_IP_INTERFACE, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome second = conformance.Parser.TryParse(BundleSamples.PLATFORM, BundleSamples.INTERFACE_COMMAND, BundleSamples.SHOW_IP_INTERFACE, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OutcomeSnapshot.Of(first), OutcomeSnapshot.Of(second));
	}
}
