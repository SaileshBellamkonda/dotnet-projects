// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.NetTiller.Templates.TextExtract.Extension;

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of the documents that the structured chain of a host builds from the records of <see cref="TextExtractCliOutputParser"/>, end to end: a template of format version 2 with typed fields
/// gives JSON numbers, Booleans and canonical strings, an absent typed cell gives no property, and a template of format version 1 gives exactly the document that it always gave.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserTypedJsonTests
{
	private const string SINGLE_COMMAND = "show one";

	private static ServiceProvider Host(LibraryTemplateProvider provider) => ConsumerCollections.Host(options => options.Providers.Add(provider));

	private static JsonNode Document(ServiceProvider host, string platform, string command, string output)
	{
		StructuredOutputParserChain chain = host.GetRequiredService<StructuredOutputParserChain>();
		StructuredParseOutcome outcome = chain.TryParse(platform, command, output, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		return outcome.Node!;
	}

	private static string Json(string command, string output)
	{
		using ServiceProvider host = Host(TypedTemplates.Provider());
		return Document(host, TypedTemplates.PLATFORM, command, output).ToJsonString();
	}

	/// <summary>A template of format version 2 with typed fields gives JSON numbers and Booleans for the typed columns and strings for the others.</summary>
	[Fact]
	public void Chain_Header2TemplateWithTypedFields_GivesNumbersAndBooleans()
	{
		// Arrange
		using ServiceProvider host = Host(TypedTemplates.Provider());

		// Act
		JsonNode document = Document(host, TypedTemplates.PLATFORM, TypedTemplates.ALL_TYPES_COMMAND, TypedTemplates.ALL_TYPES_OUTPUT);

		// Assert
		JsonObject row = Assert.IsType<JsonObject>(document[0]);
		Assert.Equal(JsonValueKind.String, row["name"]!.GetValueKind());
		Assert.Equal(JsonValueKind.Number, row["int_v"]!.GetValueKind());
		Assert.Equal(7, row["int_v"]!.GetValue<long>());
		Assert.Equal(JsonValueKind.Number, row["uint_v"]!.GetValueKind());
		Assert.Equal(ulong.MaxValue, row["uint_v"]!.GetValue<ulong>());
		Assert.Equal(JsonValueKind.True, row["bool_v"]!.GetValueKind());
		Assert.Equal(JsonValueKind.Number, row["bytes_v"]!.GetValueKind());
		Assert.Equal(10240UL, row["bytes_v"]!.GetValue<ulong>());
	}

	/// <summary>The whole document of the template with a column of each type: numbers, a Boolean and canonical strings, and the rows with an empty or an invalid cell have no property for it.</summary>
	[Fact]
	public void Chain_AllTypes_GivesTheDocumentOfTheirJsonForms()
	{
		// Arrange & Act
		string json = Json(TypedTemplates.ALL_TYPES_COMMAND, TypedTemplates.ALL_TYPES_OUTPUT);

		// Assert
		Assert.Equal(
			"[{\"name\":\"row-a\",\"int_v\":7,\"uint_v\":18446744073709551615,\"bool_v\":true,\"ipv4_v\":\"10.0.0.1\",\"ipv6_v\":\"2001:db8::1\",\"mac_v\":\"aa:bb:cc:dd:ee:ff\",\"dur_v\":\"9.00:00:00\",\"bytes_v\":10240},"
			+ "{\"name\":\"row-b\"},"
			+ "{\"name\":\"row-c\"}]",
			json);
	}

	/// <summary>Each type has its own JSON form: the canonical form of the text, a number for the integers and the byte count, and a Boolean for a flag.</summary>
	[Theory]
	[InlineData("int", "-42", "-42")]
	[InlineData("int", "+007", "7")]
	[InlineData("int", "-9223372036854775808", "-9223372036854775808")]
	[InlineData("uint", "42", "42")]
	[InlineData("uint", "18446744073709551615", "18446744073709551615")]
	[InlineData("bool", "enabled", "true")]
	[InlineData("bool", "Off", "false")]
	[InlineData("bool", "TRUE", "true")]
	[InlineData("ipv4", "10.1.2.3", "\"10.1.2.3\"")]
	[InlineData("ipv6", "2001:DB8::0:1", "\"2001:db8::1\"")]
	[InlineData("mac", "AA-BB-CC-DD-EE-FF", "\"aa:bb:cc:dd:ee:ff\"")]
	[InlineData("mac", "aabb.ccdd.eeff", "\"aa:bb:cc:dd:ee:ff\"")]
	[InlineData("duration", "3d04h", "\"3.04:00:00\"")]
	[InlineData("duration", "1:02:03", "\"01:02:03\"")]
	[InlineData("duration", "250ms", "\"00:00:00.2500000\"")]
	[InlineData("bytes", "2MiB", "2097152")]
	[InlineData("bytes", "512", "512")]
	public void Chain_TypedField_GivesTheJsonFormOfItsType(string type, string text, string expectedJson)
	{
		// Arrange
		using ServiceProvider host = Host(TypedTemplates.SingleTypeProvider(type));

		// Act
		string json = Document(host, TypedTemplates.PLATFORM, SINGLE_COMMAND, "x " + text + "\n").ToJsonString();

		// Assert
		Assert.Equal("[{\"name\":\"x\",\"value\":" + expectedJson + "}]", json);
	}

	/// <summary>An empty typed cell and an invalid typed cell have no property, whatever the type, so the document never holds a null or the bad text.</summary>
	[Theory]
	[InlineData("int", "x\n")]
	[InlineData("int", "x 12a\n")]
	[InlineData("uint", "x\n")]
	[InlineData("uint", "x -1\n")]
	[InlineData("bool", "x\n")]
	[InlineData("bool", "x maybe\n")]
	[InlineData("ipv4", "x\n")]
	[InlineData("ipv4", "x 1.2.3\n")]
	[InlineData("ipv6", "x\n")]
	[InlineData("ipv6", "x 1:2:3\n")]
	[InlineData("mac", "x\n")]
	[InlineData("mac", "x aa:bb\n")]
	[InlineData("duration", "x\n")]
	[InlineData("duration", "x 1h2d\n")]
	[InlineData("bytes", "x\n")]
	[InlineData("bytes", "x 1.5KB\n")]
	public void Chain_EmptyOrInvalidTypedCell_HasNoProperty(string type, string output)
	{
		// Arrange
		using ServiceProvider host = Host(TypedTemplates.SingleTypeProvider(type));

		// Act
		string json = Document(host, TypedTemplates.PLATFORM, SINGLE_COMMAND, output).ToJsonString();

		// Assert
		Assert.Equal("[{\"name\":\"x\"}]", json);
	}

	/// <summary>A list column and an untyped column of a template with a typed column keep their form: an array of strings, and a string, empty when the record has no value.</summary>
	[Fact]
	public void Chain_ListAndUntypedColumns_KeepTheirForm()
	{
		// Arrange & Act
		string json = Json(TypedTemplates.LISTS_COMMAND, TypedTemplates.LISTS_OUTPUT);

		// Assert
		Assert.Equal(
			"[{\"name\":\"eth0\",\"speed\":1000,\"note\":\"primary\",\"tags\":[\"red\",\"blue\"]},"
			+ "{\"name\":\"eth1\",\"note\":\"\",\"tags\":[\"green\"]},"
			+ "{\"name\":\"eth2\",\"note\":\"\",\"tags\":[]}]",
			json);
	}

	/// <summary>A column of a set is typed by the first template that declares it: an untyped column of the first template stays a string, and a column of the later template is typed, absent for a row without a partner.</summary>
	[Fact]
	public void Chain_SetWhoseFirstTemplateDeclaresTheColumnUntyped_KeepsItAString()
	{
		// Arrange & Act
		string json = Json(TypedTemplates.MIXED_COMMAND, TypedTemplates.MIXED_OUTPUT);

		// Assert
		Assert.Equal("[{\"id\":\"1\",\"speed\":\"100\",\"links\":4},{\"id\":\"2\",\"speed\":\"200\"}]", json);
	}

	/// <summary>A column of a set whose first template declares it typed is a number, and the untyped column of the second template is a string, empty for a row without a partner.</summary>
	[Fact]
	public void Chain_SetWhoseFirstTemplateDeclaresTheColumnTyped_MakesItANumber()
	{
		// Arrange & Act
		string json = Json(TypedTemplates.MIXED_REVERSED_COMMAND, TypedTemplates.MIXED_OUTPUT);

		// Assert
		Assert.Equal("[{\"id\":\"1\",\"speed\":100,\"note\":\"4\"},{\"id\":\"2\",\"speed\":200,\"note\":\"\"}]", json);
	}

	/// <summary>A template of format version 1 gives exactly the document that records of strings and lists always gave.</summary>
	[Fact]
	public void Chain_Version1Template_GivesStringsAndArraysOnly()
	{
		// Arrange & Act
		string json = Json(TypedTemplates.PLAIN_V1_COMMAND, TypedTemplates.INTERFACES_OUTPUT);

		// Assert
		Assert.Equal("[{\"name\":\"eth0\",\"status\":\"up\",\"addresses\":[\"10.0.0.1\",\"10.0.0.2\"]},{\"name\":\"eth1\",\"status\":\"down\",\"addresses\":[]}]", json);
	}

	/// <summary>The same template under a header of format version 2, with no typed field, gives the same document as under a header of format version 1.</summary>
	[Fact]
	public void Chain_Version2TemplateWithoutTypes_GivesTheDocumentOfVersion1()
	{
		// Arrange
		string version1 = Json(TypedTemplates.PLAIN_V1_COMMAND, TypedTemplates.INTERFACES_OUTPUT);

		// Act
		string version2 = Json(TypedTemplates.PLAIN_V2_COMMAND, TypedTemplates.INTERFACES_OUTPUT);

		// Assert
		Assert.Equal(version1, version2);
	}

	/// <summary>The templates of the Cisco package are of format version 1 and give the documents of strings and arrays that they always gave.</summary>
	[Fact]
	public void Chain_CiscoTemplates_GiveTheDocumentsTheyAlwaysGave()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(static options => options.Username = "u").UseTextExtractTemplates(static templates => templates.AddCiscoIosTemplates());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		string version = Document(provider, BundleSamples.PLATFORM, BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION).ToJsonString();
		string interfaces = Document(provider, BundleSamples.PLATFORM, BundleSamples.INTERFACE_COMMAND, BundleSamples.SHOW_IP_INTERFACE).ToJsonString();

		// Assert
		Assert.Equal(
			"[{\"software_image\":\"C2960X-UNIVERSALK9-M\",\"version\":\"15.2(4)E7\",\"release\":\"fc2\",\"rommon\":\"Bootstrap\",\"hostname\":\"edge-sw-01\",\"uptime\":\"3 weeks, 2 days, 4 hours, 17 minutes\",\"uptime_years\":\"\",\"uptime_weeks\":\"3\",\"uptime_days\":\"2\",\"uptime_hours\":\"4\",\"uptime_minutes\":\"17\",\"reload_reason\":\"power-on\",\"running_image\":\"c2960x-universalk9-mz.152-4.E7.bin\",\"config_register\":\"0xF\",\"restarted\":\"\",\"hardware\":[\"WS-C2960X-48FPD-L\"],\"serial\":[\"FOC1234X0AB\"],\"mac_address\":[\"00:1A:2B:3C:4D:5E\"]}]",
			version);
		Assert.Equal(
			"[{\"interface\":\"GigabitEthernet0/1\",\"link_status\":\"up\",\"protocol_status\":\"up\",\"vrf\":\"\",\"mtu\":\"1500\",\"outgoing_acl\":\"\",\"inbound_acl\":\"\",\"ip_address\":[\"10.1.1.1\",\"10.2.2.1\"],\"prefix_length\":[\"24\",\"24\"],\"ip_helper\":[]},{\"interface\":\"Loopback0\",\"link_status\":\"up\",\"protocol_status\":\"up\",\"vrf\":\"\",\"mtu\":\"\",\"outgoing_acl\":\"\",\"inbound_acl\":\"\",\"ip_address\":[\"192.0.2.1\"],\"prefix_length\":[\"32\"],\"ip_helper\":[]}]",
			interfaces);
	}
}
