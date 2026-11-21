// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0001 // The tests load the pack of the experimental Huawei package.

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Extension.ConsumerCollections;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Extension;

/// <summary>
/// Tests of the platforms that NetTiller asks for a device type whose templates belong to another platform, over the pack of the Cisco package, the pack of the Huawei package and the sources of a consumer: the own platform of the device type is asked first
/// in every source, so the rows of a consumer for it win over the fallback; the IOS-based wireless controller reaches the IOS templates and never the templates of the AireOS controller; a VRPv8 device reaches the templates of the VRP platform,
/// which are the pack of the Huawei package.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FallbackPlatformExtensionTests : IDisposable
{
	private const string OWN_TEMPLATE_NAME = "own_display_version";

	private const string OWN_TEMPLATE = """
		textextract 1

		field VER `\S+`

		state Start
			match `VRP \(R\) software, Version {{VER}}` then emit
		""";

	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	private static StructuredParseOutcome Parse(ServiceProvider host, string platform, string command, string output) =>
		host.GetRequiredService<StructuredOutputParserChain>().TryParse(platform, command, output, cancellationToken: TestContext.Current.CancellationToken);

	private static string[] Column(StructuredParseOutcome outcome, string key) =>
		[.. outcome.Node!.AsArray().Select(row => row![key]!.GetValue<string>())];

	/// <summary>With the pack of the IOS templates of the Cisco package, the wireless controller reaches the IOS template for a command only the IOS platform has.</summary>
	[Fact]
	public void TryParse_ChainWithTheIoswlcPlatform_UsesTheIosTemplateOfTheCiscoPack()
	{
		// Arrange
		using ServiceProvider host = Host(null);

		// Act
		StructuredParseOutcome outcome = Parse(host, "cisco_ioswlc", CISCO_POWER_COMMAND, PowerOutput());

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(["PS1", "PS2"], Column(outcome, "ps"));
	}

	/// <summary>With the pack of the Huawei package, a VRPv8 device reaches the templates of the VRP platform.</summary>
	[Fact]
	public void TryParse_ChainWithTheVrpv8Platform_UsesTheTemplateOfTheHuaweiPack()
	{
		// Arrange
		using ServiceProvider host = Host(static templates => templates.AddHuaweiTemplates(), null);
		string output = CuratedOutput("huawei_vrp", "display_version", "huawei_vrp_display_version");

		// Act
		StructuredParseOutcome vrpv8 = Parse(host, "huawei_vrpv8", "display version", output);
		StructuredParseOutcome vrp = Parse(host, "huawei_vrp", "display version", output);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, vrpv8.Status);
		Assert.Equal(vrp.Node!.ToJsonString(), vrpv8.Node!.ToJsonString());
		Assert.Equal(["8.180"], Column(vrpv8, "vrp_version"));
	}

	/// <summary>With no pack of the Huawei package added, a device of VRP or of VRPv8 reaches no template: the templates of the VRP platform are the pack of the Huawei package.</summary>
	/// <param name="platform">The template platform of the device type.</param>
	[Theory]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	public void TryParse_ChainWithoutThePackOfTheHuaweiPackage_FindsNoTemplateForAVrpPlatform(string platform)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(platform);
		using ServiceProvider host = Host(null);
		string output = CuratedOutput("huawei_vrp", "display_version", "huawei_vrp_display_version");

		// Act
		StructuredParseOutcome outcome = Parse(host, platform, "display version", output);

		// Assert
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
	}

	/// <summary>With no pack added, a device of the Linux platform reaches no template: the templates of the Linux platform are the pack of the Linux package.</summary>
	[Fact]
	public void TryParse_ChainWithoutThePackOfTheLinuxPackage_FindsNoTemplate()
	{
		// Arrange
		using ServiceProvider host = Host(null);
		string output = CuratedOutput("linux", "pct_list", "linux_pct_list");

		// Act
		StructuredParseOutcome outcome = Parse(host, "linux", "pct list", output);

		// Assert
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
	}

	/// <summary>With the pack of the Linux package, the Linux platform reaches the templates of the pack, and the records are those of the curated fixture of the platform.</summary>
	[Fact]
	public void TryParse_ChainWithTheLinuxPlatform_UsesTheTemplateOfTheLinuxPack()
	{
		// Arrange
		using ServiceProvider host = Host(static templates => templates.AddLinuxTemplates(), null);
		string output = CuratedOutput("linux", "pct_list", "linux_pct_list");

		// Act
		StructuredParseOutcome outcome = Parse(host, "linux", "pct list", output);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(["100", "101", "1001"], Column(outcome, "vmid"));
		Assert.Equal(["stopped", "stopped", "running"], Column(outcome, "status"));
	}

	/// <summary>With no pack added, a device of any of the three names of the VyOS platform reaches no template: the templates of VyOS are the pack of the Vyos package.</summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public void TryParse_ChainWithoutThePackOfTheVyosPackage_FindsNoTemplate(string platform)
	{
		// Arrange
		using ServiceProvider host = Host(null);
		string output = CuratedOutput("vyatta_vyos", "show_ip_bgp_summary", "vyatta_vyos_show_ip_bgp_summary");

		// Act
		StructuredParseOutcome outcome = Parse(host, platform, "show ip bgp summary", output);

		// Assert
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
	}

	/// <summary>With the pack of the Vyos package, each of the three names of the VyOS platform reaches the template of the pack, and the records are those of the curated fixture of the platform.</summary>
	/// <param name="platform">The name of the platform.</param>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public void TryParse_ChainWithAVyosPlatform_UsesTheTemplateOfTheVyosPack(string platform)
	{
		// Arrange
		using ServiceProvider host = Host(static templates => templates.AddVyosTemplates(), null);
		string output = CuratedOutput("vyatta_vyos", "show_ip_bgp_summary", "vyatta_vyos_show_ip_bgp_summary");

		// Act
		StructuredParseOutcome outcome = Parse(host, platform, "show ip bgp summary", output);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(["10.10.10.10", "123.123.123.123", "193.189.82.105"], Column(outcome, "bgp_neigh"));
		Assert.Equal(["0", "0", "Active"], Column(outcome, "state_pfxrcd"));
	}

	/// <summary>
	/// The AireOS controller has its own platform and no driver: whatever the platforms of the wireless controller of IOS are asked, the lookup reaches the sources for the controller platform and the IOS platform only, and a
	/// command that only AireOS knows is not found.
	/// </summary>
	[Fact]
	public void TryParse_ChainWithTheIoswlcPlatform_AsksTheIoswlcAndIosPlatformsAndNeverAireOs()
	{
		// Arrange
		RecordingTemplateProvider recording = new("empty", new EmptyTemplateProvider());
		using ServiceProvider host = Host(options => options.Providers.Add(recording));

		// Act
		StructuredParseOutcome outcome = Parse(host, "cisco_ioswlc", "show wlan summary", "Number of WLANs.................................. 1");

		// Assert
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
		Assert.Equal([("cisco_ioswlc", "show wlan summary"), ("cisco_ios", "show wlan summary")], recording.Finds);
	}

	/// <summary>A consumer row for the own platform of the device type is used instead of the row of the Cisco pack for the fallback platform.</summary>
	/// <param name="platform">The own platform of the device type.</param>
	[Theory]
	[InlineData("cisco_xe")]
	[InlineData("cisco_ioswlc")]
	public void TryParse_ChainWithAConsumerRowForTheOwnPlatform_UsesItInsteadOfTheIosRowOfTheCiscoPack(string platform)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(platform);
		LibraryTemplateProvider consumer = Provider(Catalog((platform, "sh(ow)? module", MODULE_TEMPLATE_NAME)), ModuleTemplates());
		using ServiceProvider host = Host(options => options.Providers.Add(consumer));

		// Act
		StructuredParseOutcome outcome = Parse(host, platform, CISCO_MODULE_COMMAND, ModuleOutput());

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(["1", "2"], Column(outcome, "slot"));
	}

	/// <summary>A consumer row for the own platform of VRPv8 is used instead of the row of the VRP platform that the pack of the Huawei package holds.</summary>
	[Fact]
	public void TryParse_ChainWithAConsumerRowForVrpv8_UsesItInsteadOfTheRowOfTheHuaweiPack()
	{
		// Arrange
		LibraryTemplateProvider consumer = Provider(Catalog(("huawei_vrpv8", "display version", OWN_TEMPLATE_NAME)), new Dictionary<string, string> { [OWN_TEMPLATE_NAME] = OWN_TEMPLATE });
		using ServiceProvider host = Host(static templates => templates.AddHuaweiTemplates(), options => options.Providers.Add(consumer));
		string output = CuratedOutput("huawei_vrp", "display_version", "huawei_vrp_display_version");

		// Act
		StructuredParseOutcome vrpv8 = Parse(host, "huawei_vrpv8", "display version", output);
		StructuredParseOutcome vrp = Parse(host, "huawei_vrp", "display version", output);

		// Assert
		Assert.Equal(["8.180"], Column(vrpv8, "ver"));
		Assert.Equal(["8.180"], Column(vrp, "vrp_version"));
	}

	/// <summary>A consumer row for the IOS platform answers for the wireless controller as well, because the IOS platform is the next one asked, in every source.</summary>
	[Fact]
	public void TryParse_ChainWithTheIoswlcPlatform_UsesAConsumerOverrideOfTheIosPlatform()
	{
		// Arrange
		string path = _directory.WriteCollection(MODULE_CATALOG, ModuleTemplates());
		using ServiceProvider host = Host(options => options.TemplateDirectory = path);

		// Act
		StructuredParseOutcome outcome = Parse(host, "cisco_ioswlc", CISCO_MODULE_COMMAND, ModuleOutput());

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(["1", "2"], Column(outcome, "slot"));
	}

	/// <summary>
	/// A consumer row for the own platform whose template does not read the output gives no records, and the lookup goes on with the IOS platform, as it does for every outcome without records.
	/// </summary>
	[Fact]
	public void TryParse_ChainWithAConsumerRowForTheOwnPlatformThatReadsNothing_GoesOnWithTheIosTemplate()
	{
		// Arrange
		LibraryTemplateProvider consumer = Provider(Catalog(("cisco_xe", "sh(ow)? power status", MODULE_TEMPLATE_NAME)), ModuleTemplates());
		using ServiceProvider host = Host(options => options.Providers.Add(consumer));

		// Act
		StructuredParseOutcome outcome = Parse(host, "cisco_xe", CISCO_POWER_COMMAND, PowerOutput());

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal(["PS1", "PS2"], Column(outcome, "ps"));
	}

	/// <summary>
	/// The platforms that the drivers fall back to are the IOS and the VRP platform: the IOS platform has entries in the pack of the Cisco package, the VRP platform in the pack of the Huawei package, and a host
	/// that adds the default templates serves both, so the lists of the drivers lead somewhere.
	/// </summary>
	[Fact]
	public void GetTemplatePlatforms_OfTheBuiltInDrivers_ListFallbackPlatformsThatTheDefaultTemplatesServe()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;
		using ServiceProvider host = Host(static templates => templates.AddEveryTemplate(), null);
		ICliOutputParser parser = host.GetRequiredService<ICliOutputParser>();
		Dictionary<string, string> commands = new(StringComparer.Ordinal) { ["cisco_ios"] = "show version", ["huawei_vrp"] = "display version" };

		// Act
		string[] fallbacks = [.. registry.DeviceTypes.SelectMany(deviceType => registry.Resolve(deviceType).GetTemplatePlatforms(deviceType).Skip(1)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["cisco_ios", "huawei_vrp"], fallbacks);
		Assert.All(fallbacks, fallback => Assert.NotEqual(ParseStatus.TemplateNotFound, parser.TryParse(fallback, commands[fallback], "\n", cancellationToken: TestContext.Current.CancellationToken).Status));
	}
}
