// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The bundled MikroTik templates against the text a real RouterOS 7.23.8 printed (<see cref="MikroTikCaptures"/>): each command runs on a <see cref="MikroTikScript"/>
/// through a real <see cref="DeviceSession"/> with the output parser of the product (the output parser of a container that uses TextExtract with the default templates), so the platform, the command
/// text and the cleaning of the output are the ones a host gets.
/// </summary>
/// <remarks>
/// <para>
/// The catalog matches a command from its start, so a command that continues the text of an entry (<c>/system resource print without-paging</c>) reaches the entry of
/// the shorter command, and a command that differs inside the text (<c>/interface print without-paging</c>, where only <c>detail</c>, <c>brief</c> and <c>terse</c> have entries) reaches none.
/// Most members of <see cref="MikroTikCaptures"/> were captured at 24 x 80 (the options that turn colours off, no width option), a few (<c>Sized</c>) at the 1000 x 511 pty NetTiller asks for; a
/// test says which of the two it plays when the width matters.
/// </para>
/// <para>
/// Every listing of the captures that has a catalog entry and holds an item gives records. A capture without an item, of which the template matches a line that is not blank, is an empty parse, a success without
/// records (<see cref="EmptyListings"/>). A capture without an item that holds blank lines only (the neighbor listing, and the read of an interface the router does not have) is a failed parse, although a rule of the
/// template matches them; of the lease listing the template matches no line, so it is a failed parse too. A command that the router refuses is a failed parse as well (<see cref="CommandsTheDeviceRefuses"/>): the reply
/// is an error and no listing.
/// </para>
/// <para>
/// The templates of the collection were written for RouterOS 6 up to 7.12. Those whose header says they were modified also read what RouterOS 7.23.8 prints: dates as <c>2026-10-31</c>, a <c>Columns:</c> line and a
/// <c>VRF</c> column in the tables, a legend of the flags in capitals, dynamic items without a number, and records wrapped over several lines at 80 columns. A column that the old layout did not have (<c>VRF</c>) is read
/// past and is no field of the record. No capture holds a comment on an item of a detail listing: the last region feeds such a line to the parser in a listing made from a capture.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MikroTikCaptureParsingTests
{
	private const string DEVICE_TYPE = "mikrotik_routeros";

	private const string NO_TEMPLATE_TEXT = "No template matches the platform and the command.";

	// A line that is no part of any listing: the parse of it fails and names the template that the command reaches.
	private const string NOT_A_LISTING = "zzz not a listing";

	// The output parser of a container that uses TextExtract with the default templates of the umbrella package: the MikroTik templates are in the MikroTik package, not in the bundle of the engine.
	private static readonly Lazy<ICliOutputParser> _parser = new(static () =>
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddEveryTemplate());
		return services.BuildServiceProvider().GetRequiredService<ICliOutputParser>();
	});

	/// <summary>Gets the commands that the router answers with an error instead of a listing: the command, the template of its entry and the error.</summary>
	/// <returns>One case per command.</returns>
	public static TheoryData<string, string, string> CommandsTheDeviceRefuses()
	{
		TheoryData<string, string, string> cases = [];
		cases.Add("/system routerboard print", "mikrotik_routeros_system_routerboard_print", "bad command name routerboard (line 1 column 9)");
		return cases;
	}

	/// <summary>Gets the commands that have no entry in the catalog: the command differs from the text of every entry of the platform.</summary>
	/// <returns>One case per command.</returns>
	public static TheoryData<string> CommandsWithoutAnEntry() =>
	[
		"/interface print without-paging",
		"/ip firewall filter print",
		"/log print",
	];

	/// <summary>Gets the commands whose capture holds no item (an empty list, or an export of nothing) and of whose capture the template matches a line that is not blank: the command and the template that reads it.</summary>
	/// <returns>One case per command.</returns>
	public static TheoryData<string, string> EmptyListings()
	{
		TheoryData<string, string> cases = [];
		cases.Add("/ip firewall filter print all without-paging", "mikrotik_routeros_ip_firewall_filter_print_all_without-paging");
		cases.Add("/ip firewall nat print all without-paging", "mikrotik_routeros_ip_firewall_nat_print_all_without-paging");
		cases.Add("/ip address export verbose", "mikrotik_routeros_ip_address_export_verbose");
		return cases;
	}

	private static async Task<CommandResult> SendAsync(string command)
	{
		ManualTimeProvider time = new();
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(time);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = DEVICE_TYPE,
			Username = "admin",
			Password = "login-p4ssword",
			Transport = TransportDescriptor.ForSshLike(),
			TimeProvider = time,
			ReadTimeout = TimeSpan.FromSeconds(10),
			ConfigReadTimeout = TimeSpan.FromSeconds(15),
			OutputParser = _parser.Value,
		};

		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, TestContext.Current.CancellationToken);
		return await session.SendCommandAsync(command, new CommandOptions { ParseOutput = true }, TestContext.Current.CancellationToken);
	}

	// A rule of the template matches the blank lines, so the parse has no diagnostic code: the error says that the template produced no records.
	private static void AssertBlankLinesOnly(string command, string template, CommandResult result)
	{
		Assert.Null(result.Parsed);
		Assert.Equal($"The template '{template}' produced no records.", result.ParseError);
		Assert.True(string.IsNullOrWhiteSpace(result.Output));

		ParseOutcome outcome = _parser.Value.TryParse(DEVICE_TYPE, command, result.Output, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Null(outcome.Failure);
		Assert.Empty(outcome.Warnings);
		Assert.True(Assert.IsType<ParseStatistics>(outcome.Statistics).RuleMatches > 0);
	}

	// The session keeps the records and the error text only, so the status, the failure and the warnings are those of the same parser over the output that the session gave it.
	// An empty parse names no template, hence the second parse, over a text that is no listing.
	private static void AssertEmptyParse(string command, string template, CommandResult result)
	{
		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		Assert.Empty(result.Parsed);

		ParseOutcome outcome = _parser.Value.TryParse(DEVICE_TYPE, command, result.Output, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal(ParseStatus.Empty, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.Null(outcome.Error);
		Assert.Null(outcome.Failure);
		Assert.Empty(outcome.Warnings);

		ParseOutcome unfit = _parser.Value.TryParse(DEVICE_TYPE, command, NOT_A_LISTING, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal(ParseStatus.Failed, unfit.Status);
		Assert.Contains("'" + template + "'", unfit.Error, StringComparison.Ordinal);
	}

	private static async Task<IReadOnlyList<ParsedRecord>> RecordsAsync(string command)
	{
		CommandResult result = await SendAsync(command);

		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		return result.Parsed;
	}

	private static int ItemLines(string output) => output.Split('\n').Count(static line => line.TrimStart() is [var first, ..] && char.IsAsciiDigit(first));

	#region Commands that parse

	/// <summary>Verifies that <c>/system identity print</c> gives one record holding the name of the router, as the capture does (one item).</summary>
	[Fact]
	public async Task Parse_SystemIdentityPrint_ReturnsOneRecordWithTheName()
	{
		// Arrange & Act
		CommandResult result = await SendAsync("/system identity print");

		// Assert
		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		ParsedRecord record = Assert.Single(result.Parsed);
		Assert.Equal("CHR", record.Values["name"]);
		Assert.Equal(1, result.Output.Split('\n').Count(static line => line.Contains("name:", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that <c>/interface print terse without-paging</c> (1000 x 511 capture) gives one record per interface of the capture, with the flag, the name, the type, the MTU and the
	/// MAC address of each, in the order of the listing.
	/// </summary>
	[Fact]
	public async Task Parse_InterfacePrintTerse_ReturnsOneRecordPerInterfaceOfTheCapture()
	{
		// Arrange & Act
		CommandResult result = await SendAsync("/interface print terse without-paging");

		// Assert
		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		Assert.Equal(ItemLines(result.Output), result.Parsed.Count);
		Assert.Equal(2, result.Parsed.Count);

		IReadOnlyDictionary<string, string> ether1 = result.Parsed[0].Values;
		Assert.Equal("0", ether1["id"]);
		Assert.Equal("R", ether1["status"]);
		Assert.Equal("ether1", ether1["name"]);
		Assert.Equal("ether", ether1["type"]);
		Assert.Equal("1500", ether1["mtu"]);
		Assert.Equal("main", ether1["vrf"]);
		Assert.Equal("52:54:00:12:34:56", ether1["mac_address"]);
		Assert.Equal("0", ether1["link_downs"]);

		IReadOnlyDictionary<string, string> loopback = result.Parsed[1].Values;
		Assert.Equal("1", loopback["id"]);
		Assert.Equal("R", loopback["status"]);
		Assert.Equal("lo", loopback["name"]);
		Assert.Equal("loopback", loopback["type"]);
		Assert.Equal("65536", loopback["mtu"]);
		Assert.Equal("00:00:00:00:00:00", loopback["mac_address"]);
	}

	/// <summary>
	/// Verifies that the read of one interface, as the port-down profile sends it (<c>... where name=ether1</c>), continues the text of the terse entry, reaches its template and gives the one
	/// record of the interface (1000 x 511 capture).
	/// </summary>
	[Fact]
	public async Task Parse_InterfacePrintTerseWhereName_ReturnsTheOneInterface()
	{
		// Arrange & Act
		CommandResult result = await SendAsync("/interface print terse without-paging where name=ether1");

		// Assert
		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		Assert.Equal(ItemLines(result.Output), result.Parsed.Count);
		IReadOnlyDictionary<string, string> record = Assert.Single(result.Parsed).Values;
		Assert.Equal("ether1", record["name"]);
		Assert.Equal("R", record["status"]);
		Assert.Equal("ether", record["type"]);
		Assert.Equal("52:54:00:12:34:56", record["mac_address"]);
	}

	/// <summary>
	/// Verifies that the read of an interface the router does not have (<c>... where name=nosuch</c>: a blank line and the prompt, no item and no error) reaches the terse template and is a failed
	/// parse: blank lines say nothing about the router, although a rule of the template matches them.
	/// </summary>
	[Fact]
	public async Task Parse_InterfacePrintTerseWhereNameOfAMissingInterface_FailsWithoutARecord()
	{
		// Arrange
		const string COMMAND = "/interface print terse without-paging where name=nosuch";

		// Act
		CommandResult result = await SendAsync(COMMAND);

		// Assert
		AssertBlankLinesOnly(COMMAND, "mikrotik_routeros_interface_print_terse_without-paging", result);
	}

	/// <summary>Verifies that the neighbor listing of a router without a neighbor, which holds blank lines only, is a failed parse as well.</summary>
	[Fact]
	public async Task Parse_NeighborCaptureOfBlankLinesOnly_FailsWithoutARecord()
	{
		// Arrange
		const string COMMAND = "/ip neighbor print detail without-paging";

		// Act
		CommandResult result = await SendAsync(COMMAND);

		// Assert
		AssertBlankLinesOnly(COMMAND, "mikrotik_routeros_ip_neighbor_print_detail", result);
	}

	#endregion

	#region Commands without an entry

	/// <summary>Verifies that a command whose text no entry of the platform covers is reported as having no template, and the raw output is returned.</summary>
	/// <param name="command">The command.</param>
	[Theory]
	[MemberData(nameof(CommandsWithoutAnEntry))]
	public async Task Parse_CommandWithoutAnEntry_ReportsThatNoTemplateMatches(string command)
	{
		// Arrange & Act
		CommandResult result = await SendAsync(command);

		// Assert
		Assert.Null(result.Parsed);
		Assert.Equal(NO_TEMPLATE_TEXT, result.ParseError);
		Assert.False(string.IsNullOrWhiteSpace(result.Output));
	}

	#endregion

	#region Empty listings

	/// <summary>Verifies that a capture without any item, of which the template matches a line that is not blank, is an empty parse: an empty list of records, with no parse error and no failure.</summary>
	/// <param name="command">The command.</param>
	/// <param name="template">The template of the entry the command reaches.</param>
	[Theory]
	[MemberData(nameof(EmptyListings))]
	public async Task Parse_CaptureWithoutAnyItem_ReturnsAnEmptyList(string command, string template)
	{
		// Arrange & Act
		CommandResult result = await SendAsync(command);

		// Assert
		AssertEmptyParse(command, template, result);
	}

	/// <summary>
	/// Verifies that the lease listing of a router without a lease (blank lines only) stays a failed parse: the template matches the header of the table and its rows, the router prints neither, so no rule
	/// matches any line (TX1010) and nothing says that the template fits the output.
	/// </summary>
	[Fact]
	public async Task Parse_DhcpLeaseListingWithoutALease_FailsBecauseNoRuleMatches()
	{
		// Arrange & Act
		CommandResult result = await SendAsync("/ip dhcp-server lease print without-paging");

		// Assert
		Assert.Null(result.Parsed);
		Assert.NotNull(result.ParseError);
		Assert.Contains("'mikrotik_routeros_ip_dhcp-server_lease_print_without-paging'", result.ParseError, StringComparison.Ordinal);
		Assert.Contains("produced no records (TX1010", result.ParseError, StringComparison.Ordinal);
	}

	#endregion

	#region Commands the device refuses

	/// <summary>
	/// Verifies that a command the router does not have (a virtual router has no board) is a failed parse that names the template, with the error of the router as the output: a refusal of the device and no gap of the
	/// template.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="template">The template of the entry the command reaches.</param>
	/// <param name="error">The error the router answers with.</param>
	[Theory]
	[MemberData(nameof(CommandsTheDeviceRefuses))]
	public async Task Parse_CommandTheDeviceRefuses_FailsWithTheErrorAsOutput(string command, string template, string error)
	{
		// Arrange & Act
		CommandResult result = await SendAsync(command);

		// Assert
		Assert.Null(result.Parsed);
		Assert.NotNull(result.ParseError);
		Assert.Contains("'" + template + "'", result.ParseError, StringComparison.Ordinal);
		Assert.Contains(error, result.Output, StringComparison.Ordinal);
	}

	#endregion

	#region Listings of RouterOS 7.23

	/// <summary>Verifies the version and the sizes that <c>/system resource print</c> reports, with and without the paging option (both 1000 x 511 captures).</summary>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData("/system resource print")]
	[InlineData("/system resource print without-paging")]
	public async Task Parse_SystemResourcePrint_ReturnsTheVersionAndTheSizes(string command)
	{
		IReadOnlyDictionary<string, string> record = Assert.Single(await RecordsAsync(command)).Values;

		Assert.Equal("7.23.8 (long-term)", record["version"].Trim());
		Assert.Equal("2026-10-08 09:46:16", record["build_time"]);
		Assert.Equal("512.0MiB", record["total_memory"]);
		Assert.Equal("4", record["cpu_count"]);
		Assert.Equal("x86_64", record["architecture_name"]);
	}

	/// <summary>Verifies the time, the date and the zone that <c>/system clock print</c> reports (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_SystemClockPrint_ReturnsTheTimeAndTheZone()
	{
		IReadOnlyDictionary<string, string> record = Assert.Single(await RecordsAsync("/system clock print")).Values;

		Assert.Equal("06:22:49", record["time"]);
		Assert.Equal("2026-10-31", record["date"]);
		Assert.Equal("manual", record["time_zone_name"]);
		Assert.Equal("+00:00", record["gmt_offset"]);
		Assert.Equal("no", record["dst_active"]);
	}

	/// <summary>Verifies that <c>/interface print detail without-paging</c> gives one record per interface, each joined from the lines it is wrapped over (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_InterfacePrintDetail_ReturnsOneRecordPerInterface()
	{
		CommandResult result = await SendAsync("/interface print detail without-paging");

		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		Assert.Equal(ItemLines(result.Output), result.Parsed.Count);
		Assert.Equal(2, result.Parsed.Count);
		IReadOnlyDictionary<string, string> ether1 = result.Parsed[0].Values;
		Assert.Equal("0", ether1["id"]);
		Assert.Equal("R", ether1["status"]);
		Assert.Equal("ether1", ether1["name"]);
		Assert.Equal("ether", ether1["type"]);
		Assert.Equal("1500", ether1["mtu"]);
		Assert.Equal("1500", ether1["actual_mtu"]);
		Assert.Equal("52:54:00:12:34:56", ether1["mac_address"]);
		Assert.Equal("2026-10-31 06:21:39", ether1["last_link_up_time"]);
		Assert.Equal("0", ether1["link_downs"]);
		IReadOnlyDictionary<string, string> loopback = result.Parsed[1].Values;
		Assert.Equal("lo", loopback["name"]);
		Assert.Equal("00:00:00:00:00:00", loopback["mac_address"]);
		Assert.Equal("0", loopback["link_downs"]);
	}

	/// <summary>Verifies that <c>/interface print brief without-paging</c> gives one record per row (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_InterfacePrintBrief_ReturnsOneRecordPerInterface()
	{
		CommandResult result = await SendAsync("/interface print brief without-paging");

		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		Assert.Equal(ItemLines(result.Output), result.Parsed.Count);
		IReadOnlyDictionary<string, string> ether1 = result.Parsed[0].Values;
		Assert.Equal("R", ether1["status"]);
		Assert.Equal("ether1", ether1["name"]);
		Assert.Equal("ether", ether1["type"]);
		Assert.Equal("1500", ether1["actual_mtu"]);
		Assert.Equal("52:54:00:12:34:56", ether1["mac_address"]);
	}

	/// <summary>Verifies that <c>/interface ethernet print without-paging</c> gives one record per row (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_InterfaceEthernetPrint_ReturnsOneRecordPerInterface()
	{
		CommandResult result = await SendAsync("/interface ethernet print without-paging");

		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		Assert.Equal(ItemLines(result.Output), result.Parsed.Count);
		IReadOnlyDictionary<string, string> ether1 = result.Parsed[0].Values;
		Assert.Equal("R", ether1["status"]);
		Assert.Equal("ether1", ether1["name"]);
		Assert.Equal("1500", ether1["mtu"]);
		Assert.Equal("52:54:00:12:34:56", ether1["mac_address"]);
		Assert.Equal("enabled", ether1["arp"]);
	}

	/// <summary>Verifies the address, the network and the interface that <c>/ip address print without-paging</c> reports (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_IpAddressPrint_ReturnsTheAddressTheNetworkAndTheInterface()
	{
		IReadOnlyDictionary<string, string> record = Assert.Single(await RecordsAsync("/ip address print without-paging")).Values;

		Assert.Equal("D", record["flags"]);
		Assert.Equal("10.0.2.15", record["ip"]);
		Assert.Equal("24", record["subnet"]);
		Assert.Equal("10.0.2.0", record["network"]);
		Assert.Equal("ether1", record["interface"]);
	}

	/// <summary>Verifies the entry that <c>/ip arp print without-paging</c> reports (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_IpArpPrint_ReturnsTheEntry()
	{
		CommandResult result = await SendAsync("/ip arp print without-paging");

		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		Assert.Equal(ItemLines(result.Output), result.Parsed.Count);
		IReadOnlyDictionary<string, string> record = result.Parsed[0].Values;
		Assert.Equal("DC", record["flags"]);
		Assert.Equal("10.0.2.2", record["ip_address"]);
		Assert.Equal("52:55:0A:00:02:02", record["mac_address"]);
		Assert.Equal("ether1", record["interface"]);
		Assert.Equal("reachable", record["status"]);
	}

	/// <summary>Verifies the entry that <c>/ip arp print terse without-paging</c> reports (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_IpArpPrintTerse_ReturnsTheEntry()
	{
		CommandResult result = await SendAsync("/ip arp print terse without-paging");

		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		Assert.Equal(ItemLines(result.Output), result.Parsed.Count);
		IReadOnlyDictionary<string, string> record = result.Parsed[0].Values;
		Assert.Equal("10.0.2.2", record["address"]);
		Assert.Equal("52:55:0A:00:02:02", record["mac_address"]);
		Assert.Equal("ether1", record["interface"]);
		Assert.Equal("no", record["published"]);
	}

	/// <summary>Verifies that <c>/ip route print terse without-paging</c> gives one record per route, the dynamic routes without a number included (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_IpRoutePrintTerse_ReturnsOneRecordPerRoute()
	{
		IReadOnlyList<ParsedRecord> routes = await RecordsAsync("/ip route print terse without-paging");

		Assert.Equal(2, routes.Count);
		Assert.Equal("DAd", routes[0].Values["flags"]);
		Assert.Equal("0.0.0.0", routes[0].Values["destination_address"]);
		Assert.Equal("0", routes[0].Values["destination_address_subnet"]);
		Assert.Equal("10.0.2.2", routes[0].Values["gateway"]);
		Assert.Equal("1", routes[0].Values["distance"]);
		Assert.Equal("ether1", routes[1].Values["gateway"]);
		Assert.Equal("10.0.2.15%ether1", routes[1].Values["local_address"]);
	}

	/// <summary>
	/// Verifies that <c>/ip route print detail</c> gives one record per route at both widths: the 1000 x 511 capture keeps a route on one line, and the 24 x 80 capture wraps the legend and each route over three.
	/// </summary>
	/// <param name="command">The command: without the paging option the 1000 x 511 capture, with it the 24 x 80 one.</param>
	[Theory]
	[InlineData("/ip route print detail")]
	[InlineData("/ip route print detail without-paging")]
	public async Task Parse_IpRoutePrintDetail_ReturnsOneRecordPerRoute(string command)
	{
		IReadOnlyList<ParsedRecord> routes = await RecordsAsync(command);

		Assert.Equal(2, routes.Count);
		IReadOnlyDictionary<string, string> first = routes[0].Values;
		Assert.Equal("D", first["dynamic"]);
		Assert.Equal("A", first["active"]);
		Assert.Equal("d", first["protocol"]);
		Assert.Equal("0.0.0.0", first["network"]);
		Assert.Equal("0", first["mask"]);
		Assert.Equal("10.0.2.2", first["gateway"]);
		Assert.Equal("1", first["distance"]);
		IReadOnlyDictionary<string, string> second = routes[1].Values;
		Assert.Equal("c", second["protocol"]);
		Assert.Equal("10.0.2.0", second["network"]);
		Assert.Equal("ether1", second["gateway"]);
		Assert.Equal("0", second["distance"]);
	}

	/// <summary>Verifies the community that <c>/snmp community print without-paging</c> reports (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_SnmpCommunityPrint_ReturnsTheCommunity()
	{
		IReadOnlyDictionary<string, string> record = Assert.Single(await RecordsAsync("/snmp community print without-paging")).Values;

		Assert.Equal("*", record["flags"]);
		Assert.Equal("public", record["name"]);
		Assert.Equal("::/0", record["addresses"]);
		Assert.Equal("yes", record["read_access"]);
		Assert.Equal("no", record["write_access"]);
	}

	/// <summary>Verifies the user that <c>/user print without-paging</c> reports, with the comment that the listing prints above its row (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_UserPrint_ReturnsTheUserWithTheComment()
	{
		IReadOnlyDictionary<string, string> record = Assert.Single(await RecordsAsync("/user print without-paging")).Values;

		Assert.Equal("admin", record["name"]);
		Assert.Equal("full", record["group"]);
		Assert.Equal("2026-10-31 06:21:51", record["last_logged_in"]);
		Assert.Equal("system default user", record["comment"]);
	}

	/// <summary>Verifies the session that <c>/user active print without-paging</c> reports (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_UserActivePrint_ReturnsTheSession()
	{
		IReadOnlyDictionary<string, string> record = Assert.Single(await RecordsAsync("/user active print without-paging")).Values;

		Assert.Equal("2026-10-31 06:21:52", record["when"]);
		Assert.Equal("admin", record["name"]);
		Assert.Equal("ssh", record["via"]);
	}

	/// <summary>Verifies that <c>/log print detail without-paging</c> gives one record per entry, each joined from the lines it is wrapped over (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_LogPrintDetail_ReturnsOneRecordPerEntry()
	{
		CommandResult result = await SendAsync("/log print detail without-paging");

		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		Assert.Equal(result.Output.Split('\n').Count(static line => line.TrimStart().StartsWith("time=", StringComparison.Ordinal)), result.Parsed.Count);
		IReadOnlyDictionary<string, string> first = result.Parsed[0].Values;
		Assert.Equal("2026-10-31 06:21:38", first["datetime"]);
		Assert.Equal("2026", first["year"]);
		Assert.Equal("10", first["month"]);
		Assert.Equal("31", first["day"]);
		Assert.Equal("system,info", first["topic"]);
		Assert.Equal("router rebooted", first["message"]);
		IReadOnlyDictionary<string, string> third = result.Parsed[2].Values;
		Assert.Equal("interface,info", third["topic"]);
		Assert.Equal("ether1 link up (speed 1G, full duplex)", third["message"]);
		Assert.All(result.Parsed, static record => Assert.NotEqual(string.Empty, record.Values["message"]));
	}

	/// <summary>Verifies the replies and the summary that <c>/ping</c> reports: times with microseconds, and a summary wrapped before <c>max-rtt</c> (24 x 80 capture).</summary>
	[Fact]
	public async Task Parse_Ping_ReturnsTheRepliesAndTheSummary()
	{
		ParsedRecord record = Assert.Single(await RecordsAsync("/ping 127.0.0.1 count=2"));

		Assert.Equal("2", record.Values["sent"]);
		Assert.Equal("2", record.Values["received"]);
		Assert.Equal("0", record.Values["packet_loss"]);
		Assert.Equal("3ms789us", record.Values["min_rtt"]);
		Assert.Equal("5ms47us", record.Values["avg_rtt"]);
		Assert.Equal("6ms305us", record.Values["max_rtt"]);
		Assert.Equal(["6ms305us", "3ms789us"], record.ListValues["time"]);
	}

	#endregion

	#region Comments, in listings made from the captures

	/// <summary>
	/// Verifies that a comment line, which the router writes as <c>;;; text</c>, does not stop a listing: a detail listing carries it on the line of the item, and a table on a line of its own above the row. No capture
	/// holds such a detail or interface listing, so the line is put into the capture here.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="itemStart">The text of the capture at which the first item starts.</param>
	/// <param name="replacement">The same text with the comment.</param>
	/// <param name="field">The field that holds the comment, or <see langword="null"/> when the template has none.</param>
	[Theory]
	[InlineData("/interface print detail without-paging", " 0   R   name=", " 0   R   ;;; uplink\n         name=", "description")]
	[InlineData("/ip route print detail without-paging", "   DAd   dst-address=", "   DAd   ;;; uplink\n         dst-address=", "comment")]
	[InlineData("/ip address print without-paging", "0 D 10.0.2.15", ";;; uplink\n0 D 10.0.2.15", "comment")]
	[InlineData("/interface print brief without-paging", "0 R ether1", ";;; uplink\n0 R ether1", null)]
	[InlineData("/interface ethernet print without-paging", "0 R ether1", ";;; uplink\n0 R ether1", null)]
	public async Task Parse_ListingWithACommentLine_StillGivesTheRecords(string command, string itemStart, string replacement, string? field)
	{
		// Arrange
		CommandResult result = await SendAsync(command);
		Assert.NotNull(result.Parsed);
		string listing = result.Output.ReplaceLineEndings("\n");
		Assert.Contains(itemStart, listing, StringComparison.Ordinal);

		// Act
		ParseOutcome outcome = _parser.Value.TryParse(DEVICE_TYPE, command, listing.Replace(itemStart, replacement, StringComparison.Ordinal), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(result.Parsed.Count, outcome.Records.Count);
		if (field is not null)
		{
			// The detail listing of the interfaces collects its comment lines in a list.
			ParsedRecord first = outcome.Records[0];
			Assert.Equal("uplink", first.Values.TryGetValue(field, out string? comment) ? comment : Assert.Single(first.ListValues[field]));
		}
	}

	#endregion
}
