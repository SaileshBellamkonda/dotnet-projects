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
/// Only two commands give records today: <c>/system identity print</c> and <c>/interface print terse without-paging</c> (also with the <c>where</c> clause of the port-down read, which the start-anchored match sends to the same template). A capture without an item, of which the template matches a line that is not blank, is an
/// empty parse, a success without records (<see cref="EmptyListings"/>). A capture without an item that holds blank lines only (the neighbor listing, and the read of an interface the router does not have) is a failed parse,
/// although a rule of the template matches them; of the lease listing the template matches no line, so it is a failed parse too. The templates of the collection were written for RouterOS 6 up to 7.12, and
/// RouterOS 7.23.8 prints the dates as <c>2026-10-31</c> where they expect <c>oct/31/2026</c>, adds a <c>Columns:</c> line and a <c>VRF</c> column to the tables, prints the legend of the flags in
/// capitals and with other letters, and leaves the item number out of the rows of dynamic items. The commands that fail for such a reason are in
/// <see cref="CapturesThatTheTemplateDoesNotFit"/> with the line that stops them, so a change of the template or of the bundle turns the case red and the case is moved to the first group. The three
/// skipped tests are the checks a human would make on a parsed result, ready to run once the template accepts the capture.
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

	/// <summary>Gets the commands whose capture the template of the entry cannot read: the command, the template, the code of the failure, and the line of the capture that stops it.</summary>
	/// <returns>One case per command.</returns>
	public static TheoryData<string, string, string, string> CapturesThatTheTemplateDoesNotFit()
	{
		TheoryData<string, string, string, string> cases = [];
		cases.Add("/system resource print", "mikrotik_routeros_system_resource_print", "TX1001", "build-time is printed as 2026-10-08 09:46:16; the template takes Mon/DD/YYYY, so the line reaches the rule that aborts");
		cases.Add("/system resource print without-paging", "mikrotik_routeros_system_resource_print", "TX1001", "the same template as without the option, and the same build-time line");
		cases.Add("/system clock print", "mikrotik_routeros_system_clock_print", "TX1001", "date is printed as 2026-10-31; the template takes three letters, a slash, two digits, a slash and the year");
		cases.Add("/system routerboard print", "mikrotik_routeros_system_routerboard_print", "TX1001", "a virtual router answers with an error (bad command name routerboard), which no rule of the template reads");
		cases.Add("/interface print detail without-paging", "mikrotik_routeros_interface_print_detail", "TX1001", "the legend of the flags is in capitals (Flags: D - DYNAMIC; ...) and at 24 x 80 runs over two lines; the template takes dynamic, disabled, running, slave");
		cases.Add("/interface print brief without-paging", "mikrotik_routeros_interface_print_brief", "TX1001", "the first line is Flags: R - RUNNING; the template takes the legend of RouterOS 6 and the columns L2MTU and MAX-L2MTU");
		cases.Add("/interface ethernet print without-paging", "mikrotik_routeros_interface_ethernet_print", "TX1010", "the legend and the header (no SWITCH column) are not the ones of the template, so no rule matches any line");
		cases.Add("/ip address print without-paging", "mikrotik_routeros_ip_address_print", "TX1001", "the Columns: line ends with VRF, and the table has a VRF column; the template ends the list of columns at INTERFACE");
		cases.Add("/ip route print terse without-paging", "mikrotik_routeros_ip_route_print_terse_without-paging", "TX1001", "the rows of dynamic routes start with the flags (DAd, DAc) and no item number, and the template requires the number and takes the flag letters of RouterOS 6");
		cases.Add("/ip route print detail without-paging", "mikrotik_routeros_ip_route_print_detail", "TX1001", "the legend of the flags (Flags: D - DYNAMIC; X - DISABLED, ...) is not the one of RouterOS 6, so the first line aborts; the 24 x 80 capture also wraps each route over three lines, and the template reads one route per line");
		cases.Add("/ip route print detail", "mikrotik_routeros_ip_route_print_detail", "TX1001", "the 1000 x 511 capture: the same legend line stops the template, so the width is not the cause");
		cases.Add("/ip arp print without-paging", "mikrotik_routeros_ip_arp_print_without-paging", "TX1010", "the header ends with INTERFACE VRF STATUS and the template ends it at INTERFACE with an optional STATUS, so no rule matches");
		cases.Add("/ip arp print terse without-paging", "mikrotik_routeros_ip_arp_print_terse_without-paging", "TX1001", "the row continues with status=reachable vrf=main after published=no, and the template ends at published");
		cases.Add("/snmp community print without-paging", "mikrotik_routeros_snmp_community_print_without-paging", "TX1010", "the header starts in column 0 and the template requires a blank before the #, so no rule matches");
		cases.Add("/user print without-paging", "mikrotik_routeros_user_print", "TX1001", "the legend is Flags: E - EXPIRED and the columns are NAME GROUP LAST-LOGGED-IN INACTIVITY-POLICY; the template takes X - disabled and an ADDRESS column");
		cases.Add("/user active print without-paging", "mikrotik_routeros_user_active_print", "TX1001", "the first line is Columns: WHEN, NAME, ADDRESS, VIA, which no rule of the template reads");
		cases.Add("/log print detail without-paging", "mikrotik_routeros_log_print_detail_without-paging", "TX1010", "time is printed with the date as 2026-10-31 06:21:38, and at 24 x 80 topics= and message= are wrapped onto separate lines; the template reads one line with a date of three letters");
		cases.Add("/ping 127.0.0.1 count=2", "mikrotik_routeros_ping", "TX1001", "times are printed as 6ms305us, the template reads whole milliseconds, and at 24 x 80 the summary wraps before max-rtt");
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

	#region Captures the templates do not fit

	/// <summary>
	/// Verifies, for each command whose capture the template of its entry cannot read, which template the command reaches and how the parse fails, so that the limit is a stated fact and not a
	/// silent miss; the raw output is returned with the error.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="template">The template of the entry the command reaches.</param>
	/// <param name="code">The code of the failure.</param>
	/// <param name="reason">The line of the capture, or the property of the capture, that the template does not read.</param>
	[Theory]
	[MemberData(nameof(CapturesThatTheTemplateDoesNotFit))]
	public async Task Parse_CaptureThatTheTemplateDoesNotFit_FailsNamingTheTemplate(string command, string template, string code, string reason)
	{
		// Arrange & Act
		CommandResult result = await SendAsync(command);

		// Assert
		Assert.Null(result.Parsed);
		Assert.NotNull(result.ParseError);
		Assert.Contains("'" + template + "'", result.ParseError, StringComparison.Ordinal);
		Assert.True(result.ParseError.Contains(code, StringComparison.Ordinal), $"{code} was expected because: {reason}. The error is: {result.ParseError}");
		Assert.False(string.IsNullOrWhiteSpace(result.Output));
	}

	/// <summary>
	/// Verifies that the route listing with the details fails the same way at both widths: the capture at 1000 x 511 keeps each route on one line and the capture at 24 x 80 wraps it, and both
	/// reach the same template and stop at the same kind of failure, so the width is not what keeps the template from parsing them.
	/// </summary>
	[Fact]
	public async Task Parse_IpRoutePrintDetail_FailsAtBothWidths()
	{
		// Arrange
		const string ROUTE_ON_ONE_LINE = "dst-address=0.0.0.0/0 routing-table=main gateway=10.0.2.2 immediate-gw=10.0.2.2%ether1 distance=1 scope=30 target-scope=10 vrf-interface=ether1";

		// Act
		CommandResult wide = await SendAsync("/ip route print detail");
		CommandResult narrow = await SendAsync("/ip route print detail without-paging");

		// Assert
		Assert.Contains(ROUTE_ON_ONE_LINE, wide.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(ROUTE_ON_ONE_LINE, narrow.Output, StringComparison.Ordinal);
		Assert.Null(wide.Parsed);
		Assert.Null(narrow.Parsed);
		Assert.NotNull(wide.ParseError);
		Assert.NotNull(narrow.ParseError);
		Assert.Contains("'mikrotik_routeros_ip_route_print_detail'", wide.ParseError, StringComparison.Ordinal);
		Assert.Contains("'mikrotik_routeros_ip_route_print_detail'", narrow.ParseError, StringComparison.Ordinal);
		Assert.Contains("TX1001", wide.ParseError, StringComparison.Ordinal);
		Assert.Contains("TX1001", narrow.ParseError, StringComparison.Ordinal);
	}

	#endregion

	#region What a human would check once the templates read the capture

	/// <summary>Verifies the version and the sizes that <c>/system resource print</c> reports. Skipped: the template does not read the build-time line of RouterOS 7.23.8.</summary>
	[Fact(Skip = "mikrotik_routeros_system_resource_print takes build-time as Mon/DD/YYYY hh:mm:ss and RouterOS 7.23.8 prints 2026-10-08 09:46:16; the line reaches the abort rule. The values keep the blanks that pad the lines of the capture, hence the trim.")]
	public async Task Parse_SystemResourcePrint_ReturnsTheVersionAndTheSizes()
	{
		// Arrange & Act
		CommandResult result = await SendAsync("/system resource print");

		// Assert
		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		IReadOnlyDictionary<string, string> record = Assert.Single(result.Parsed).Values;
		Assert.Equal("7.23.8 (long-term)", record["version"].Trim());
		Assert.Equal("512.0MiB", record["total_memory"]);
		Assert.Equal("4", record["cpu_count"]);
		Assert.Equal("x86_64", record["architecture_name"]);
	}

	/// <summary>Verifies the time and the zone that <c>/system clock print</c> reports. Skipped: the template does not read the date of RouterOS 7.23.8.</summary>
	[Fact(Skip = "mikrotik_routeros_system_clock_print takes date as three letters, a slash, two digits, a slash and the year; RouterOS 7.23.8 prints 2026-10-31, and the line reaches the abort rule.")]
	public async Task Parse_SystemClockPrint_ReturnsTheTimeAndTheZone()
	{
		// Arrange & Act
		CommandResult result = await SendAsync("/system clock print");

		// Assert
		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		IReadOnlyDictionary<string, string> record = Assert.Single(result.Parsed).Values;
		Assert.Equal("06:22:49", record["time"]);
		Assert.Equal("manual", record["time_zone_name"]);
		Assert.Equal("+00:00", record["gmt_offset"]);
		Assert.Equal("no", record["dst_active"]);
	}

	/// <summary>Verifies the address, the network and the interface that <c>/ip address print without-paging</c> reports. Skipped: the template does not read the VRF column of RouterOS 7.23.8.</summary>
	[Fact(Skip = "mikrotik_routeros_ip_address_print ends the Columns: line and the header at INTERFACE; RouterOS 7.23.8 adds VRF to both, and the Columns: line reaches the abort rule.")]
	public async Task Parse_IpAddressPrint_ReturnsTheAddressTheNetworkAndTheInterface()
	{
		// Arrange & Act
		CommandResult result = await SendAsync("/ip address print without-paging");

		// Assert
		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		IReadOnlyDictionary<string, string> record = Assert.Single(result.Parsed).Values;
		Assert.Equal("10.0.2.15", record["ip"]);
		Assert.Equal("24", record["subnet"]);
		Assert.Equal("10.0.2.0", record["network"]);
		Assert.Equal("ether1", record["interface"]);
	}

	#endregion
}
