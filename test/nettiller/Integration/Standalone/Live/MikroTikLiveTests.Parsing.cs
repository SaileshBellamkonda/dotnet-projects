// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

public sealed partial class MikroTikLiveTests
{
	/// <summary>
	/// Verifies, on the real node, the classification that <c>MikroTikCaptureParsingTests</c> pins for the captured replies: one session with the output parser of the product (the MikroTik templates of the MikroTik package, served through the default templates of the umbrella,
	/// the lookup of that test) sends the same thirty commands, and each reaches the same template and ends the same way as its capture did: parsed, no template, an empty parse (a success without records), or a template that failed
	/// with the same diagnostic code. The row asserts the template and the code and never a count of rows that depends on the state of the router (the interface listing holds at least <c>ether1</c>, <c>lo</c> and the
	/// bridge of the row), and never a value that differs per router, so no failure message carries a line of the output; the messages hold the command, the fixed wording of the parse error and a count. The one read
	/// that names an interface asks for the bridge that the row creates, and the bridge is removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Parse_TheMikroTikTemplates_ClassifyTheLiveRepliesAsTheirCapturesAreClassified()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, _templateRunLimit);
		ParseCase[] cases = TemplatedCommands(TEMPLATE_BRIDGE);

		// Act
		List<ParseObservation> observed = [];
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(WithOutputParser(router.Node.Connection), limit.Token);
			await using (session)
			{
				_ = await session.SendConfigAsync([$"/interface bridge add name={TEMPLATE_BRIDGE}"], _send, limit.Token);
				foreach (ParseCase parseCase in cases)
				{
					CommandResult? result = null;
					Exception? failure = await Record.ExceptionAsync(async () =>
					{
						result = await session.SendCommandAsync(parseCase.Command, new CommandOptions { ParseOutput = true }, limit.Token);
					});
					observed.Add(new ParseObservation(parseCase, result, failure?.GetType().Name));
				}
			}
		}
		finally
		{
			await RestoreAsync(router, RemoveBridge(TEMPLATE_BRIDGE));
		}

		foreach (ParseObservation item in observed)
		{
			Note($"{item.Case.Command}: {Describe(item)}");
		}

		string[] mismatches = [.. observed.Where(static item => !Matches(item)).Select(static item => $"{item.Case.Command}: expected {item.Case.Describe()}, got {Describe(item)}")];
		CommandResult? identity = ResultOf(observed, IDENTITY_PRINT);
		CommandResult? interfaces = ResultOf(observed, INTERFACES);
		CommandResult? bridge = ResultOf(observed, INTERFACE_BY_NAME + TEMPLATE_BRIDGE);

		// Assert
		Assert.Equal(cases.Length, observed.Count);
		Assert.Empty(mismatches);
		Assert.NotNull(identity?.Parsed);
		Assert.Equal(IDENTITY, Assert.Single(identity.Parsed).Values["name"]);
		Assert.NotNull(interfaces?.Parsed);
		string[] names = [.. interfaces.Parsed.Select(static record => record.Values["name"])];
		Assert.Equal(RouterOsListing.Items(interfaces.Output).Count(), names.Length);
		Assert.Contains("ether1", names);
		Assert.Contains("lo", names);
		Assert.Contains(TEMPLATE_BRIDGE, names);
		Assert.NotNull(bridge?.Parsed);
		Assert.Equal(RouterOsListing.Items(bridge.Output).Count(), bridge.Parsed.Count);
		IReadOnlyDictionary<string, string> bridgeRecord = Assert.Single(bridge.Parsed).Values;
		Assert.Equal(TEMPLATE_BRIDGE, bridgeRecord["name"]);
		Assert.Equal("bridge", bridgeRecord["type"]);
	}

	/// <summary>Lists the commands of <c>MikroTikCaptureParsingTests</c>, in its order, with the classification that test pins for the capture of each.</summary>
	/// <param name="bridge">The bridge that the read of one interface asks for, in place of <c>ether1</c> of the capture.</param>
	/// <returns>One case per command.</returns>
	private static ParseCase[] TemplatedCommands(string bridge) =>
	[
		// Commands that parse.
		Parses(IDENTITY_PRINT),
		Parses(INTERFACES),
		Parses(INTERFACE_BY_NAME + bridge),
		NoRecords(INTERFACE_BY_NAME + "nosuch", "mikrotik_routeros_interface_print_terse_without-paging"),

		// Commands without an entry.
		WithoutAnEntry("/interface print without-paging"),
		WithoutAnEntry("/ip firewall filter print"),
		WithoutAnEntry("/log print"),

		// Listings without an item; of the neighbor listing only blank lines match and of the lease listing no line does.
		NoRecords("/ip neighbor print detail without-paging", "mikrotik_routeros_ip_neighbor_print_detail"),
		Fails("/ip dhcp-server lease print without-paging", "mikrotik_routeros_ip_dhcp-server_lease_print_without-paging", "TX1010"),
		Empty("/ip firewall filter print all without-paging", "mikrotik_routeros_ip_firewall_filter_print_all_without-paging"),
		Empty("/ip firewall nat print all without-paging", "mikrotik_routeros_ip_firewall_nat_print_all_without-paging"),
		Empty("/ip address export verbose", "mikrotik_routeros_ip_address_export_verbose"),

		// Captures that the template of the entry does not fit.
		Fails("/system resource print", "mikrotik_routeros_system_resource_print", "TX1001"),
		Fails("/system resource print without-paging", "mikrotik_routeros_system_resource_print", "TX1001"),
		Fails("/system clock print", "mikrotik_routeros_system_clock_print", "TX1001"),
		Fails("/system routerboard print", "mikrotik_routeros_system_routerboard_print", "TX1001"),
		Fails("/interface print detail without-paging", "mikrotik_routeros_interface_print_detail", "TX1001"),
		Fails("/interface print brief without-paging", "mikrotik_routeros_interface_print_brief", "TX1001"),
		Fails("/interface ethernet print without-paging", "mikrotik_routeros_interface_ethernet_print", "TX1010"),
		Fails("/ip address print without-paging", "mikrotik_routeros_ip_address_print", "TX1001"),
		Fails("/ip route print terse without-paging", "mikrotik_routeros_ip_route_print_terse_without-paging", "TX1001"),
		Fails("/ip route print detail without-paging", "mikrotik_routeros_ip_route_print_detail", "TX1001"),
		Fails("/ip route print detail", "mikrotik_routeros_ip_route_print_detail", "TX1001"),
		Fails("/ip arp print without-paging", "mikrotik_routeros_ip_arp_print_without-paging", "TX1010"),
		Fails("/ip arp print terse without-paging", "mikrotik_routeros_ip_arp_print_terse_without-paging", "TX1001"),
		Fails("/snmp community print without-paging", "mikrotik_routeros_snmp_community_print_without-paging", "TX1010"),
		Fails("/user print without-paging", "mikrotik_routeros_user_print", "TX1001"),
		Fails("/user active print without-paging", "mikrotik_routeros_user_active_print", "TX1001"),
		Fails("/log print detail without-paging", "mikrotik_routeros_log_print_detail_without-paging", "TX1010"),
		Fails("/ping 127.0.0.1 count=2", "mikrotik_routeros_ping", "TX1001"),
	];

	private static ParseCase Parses(string command) => new(command, ParseKind.Parsed, null, null);

	private static ParseCase WithoutAnEntry(string command) => new(command, ParseKind.NoTemplate, null, null);

	private static ParseCase Empty(string command, string template) => new(command, ParseKind.Empty, template, null);

	private static ParseCase NoRecords(string command, string template) => new(command, ParseKind.NoRecords, template, null);

	private static ParseCase Fails(string command, string template, string code) => new(command, ParseKind.Failed, template, code);

	/// <summary>Copies the options of the node and gives the copy the output parser of the product, the one <c>MikroTikCaptureParsingTests</c> gives its scripted session.</summary>
	/// <param name="connection">The options of the node.</param>
	/// <returns>The options of a session that parses.</returns>
	private static DeviceConnectionOptions WithOutputParser(DeviceConnectionOptions connection) =>
		new()
		{
			Host = connection.Host,
			Port = connection.Port,
			DeviceType = connection.DeviceType,
			Username = connection.Username,
			Password = connection.Password,
			Transport = connection.Transport,
			ConnectionTimeout = connection.ConnectionTimeout,
			ReadTimeout = connection.ReadTimeout,
			ConfigReadTimeout = connection.ConfigReadTimeout,
			SessionCloseTimeout = connection.SessionCloseTimeout,
			DriverRegistry = connection.DriverRegistry,
			OutputParser = _parser.Value,
		};

	private static CommandResult? ResultOf(List<ParseObservation> observed, string command) => observed.Find(item => string.Equals(item.Case.Command, command, StringComparison.Ordinal))?.Result;

	/// <summary>Says whether the reply of the router is classified as the case expects.</summary>
	/// <param name="item">The case and what the router answered.</param>
	/// <returns><see langword="true"/> when the reply was parsed into records, was an empty parse, gave no record from blank lines or failed as the case says. The error of a parse is fixed wording (template names and diagnostic codes), so it is compared as text.</returns>
	private static bool Matches(ParseObservation item)
	{
		if (item.Result is not { } result)
		{
			return false;
		}

		string error = result.ParseError ?? string.Empty;
		return item.Case.Kind switch
		{
			ParseKind.Parsed => result.Parsed is { Count: > 0 } && result.ParseError is null,
			ParseKind.NoTemplate => result.Parsed is null && string.Equals(error, NO_TEMPLATE_TEXT, StringComparison.Ordinal),
			ParseKind.Empty => result.Parsed is { Count: 0 } && result.ParseError is null && IsEmptyParseOf(item.Case, result.Output),
			ParseKind.NoRecords => result.Parsed is null && string.Equals(error, $"The template '{item.Case.Template}' produced no records.", StringComparison.Ordinal),
			_ => result.Parsed is null && error.Contains("'" + item.Case.Template + "'", StringComparison.Ordinal) && error.Contains(item.Case.Code!, StringComparison.Ordinal),
		};
	}

	/// <summary>Says what the session does not keep of an empty parse: the parser calls the reply empty, with no error, failure or warning, and the command reaches the template of the case.</summary>
	/// <param name="expected">The case; its template is the one that the command reaches.</param>
	/// <param name="output">The reply, as the session gave it to the parser.</param>
	/// <returns><see langword="true"/> when both hold. An empty parse names no template, so the template is read from the failure of a text that is no listing.</returns>
	private static bool IsEmptyParseOf(ParseCase expected, string output)
	{
		ParseOutcome outcome = _parser.Value.TryParse(MikroTikRouterLab.DEVICE_TYPE, expected.Command, output);
		ParseOutcome unfit = _parser.Value.TryParse(MikroTikRouterLab.DEVICE_TYPE, expected.Command, NOT_A_LISTING);
		return outcome is { Status: ParseStatus.Empty, Records.Count: 0, Error: null, Failure: null, Warnings.Count: 0 }
			&& unfit.Error?.Contains("'" + expected.Template + "'", StringComparison.Ordinal) == true;
	}

	/// <summary>Describes what the router answered, without a line of the output: the number of records, or the fixed wording of the parse error.</summary>
	/// <param name="item">The case and what the router answered.</param>
	/// <returns>The description.</returns>
	private static string Describe(ParseObservation item) =>
		item.Result is not { } result
			? $"a send that threw {item.Thrown}"
			: result.Parsed is { } records ? $"{records.Count} record(s)" : result.ParseError ?? "no parse error and no records";

	private enum ParseKind
	{
		Parsed,
		NoTemplate,
		Empty,
		NoRecords,
		Failed,
	}

	/// <summary>A command and the classification of its reply.</summary>
	/// <param name="Command">The command.</param>
	/// <param name="Kind">How the reply is classified.</param>
	/// <param name="Template">The template that the command reaches, for the kinds that name one.</param>
	/// <param name="Code">The diagnostic code of the failure, for <see cref="ParseKind.Failed"/>.</param>
	private sealed record ParseCase(string Command, ParseKind Kind, string? Template, string? Code)
	{
		/// <summary>Describes the classification for a failure message.</summary>
		/// <returns>The description.</returns>
		public string Describe() =>
			Kind switch
			{
				ParseKind.Parsed => "records",
				ParseKind.NoTemplate => "no template",
				ParseKind.Empty => $"template '{Template}' with an empty parse",
				ParseKind.NoRecords => $"template '{Template}' failing without a record",
				_ => $"template '{Template}' failing with {Code}",
			};
	}

	/// <summary>A case and the reply of the router to it.</summary>
	/// <param name="Case">The case.</param>
	/// <param name="Result">The reply, or <see langword="null"/> when the send threw.</param>
	/// <param name="Thrown">The type of the exception, or <see langword="null"/> when the send returned.</param>
	private sealed record ParseObservation(ParseCase Case, CommandResult? Result, string? Thrown);
}
