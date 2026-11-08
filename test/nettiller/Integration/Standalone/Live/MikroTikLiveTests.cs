// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The <c>mikrotik_routeros</c> driver against a real RouterOS 7 node (a Cloud Hosted Router that a community container image runs in QEMU, deployed by containerlab), through the public client and session API
/// only: the rows every router class runs, plus the version and the identity (which changes the prompt), the export and its volatile header, a filtered listing and the administrative state of interfaces
/// that the rows create themselves, the two shapes of a rejected command, the lines after a rejected line, the reuse of a session after a rejection, cancellation, and the question a command leaves open
/// when an argument is missing, and the MikroTik templates of the MikroTik package (served through the default templates of the umbrella) read on the real router: the classification of the replies that the scripted parsing test pins for the captures.
/// </summary>
/// <remarks>
/// <para>
/// The node has one network card, the one that carries the SSH session, and a containerlab link never reaches it, so the rows read and change only what they create on the router: a bridge, and a VLAN on it.
/// They never touch <c>ether1</c>. RouterOS has no configuration mode, no commit and no save: a line takes effect when it is entered, so every row that changes the router puts it back in a <see langword="finally"/>
/// block, with a send that does not fail when the object is already gone (<c>remove [find name=...]</c>).
/// </para>
/// <para>
/// The export holds the system id of the router, which is different on every router: no row asserts its value or writes it to the output, and the failure messages of the export row carry counts and line numbers
/// instead of text. The statements about the wording of rejections are those of the default image (RouterOS 7.23.8); an image named by <see cref="MikroTikRouterLab.IMAGE_VARIABLE"/> may word them differently.
/// </para>
/// </remarks>
/// <param name="lab">The RouterOS lab.</param>
[Trait("Category", "Docker")]
[Trait("Category", "ContainerLab")]
[Trait("Lab", "MikroTik")]
[Collection(RouterLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class MikroTikLiveTests(MikroTikRouterLab lab) : RouterLiveTests<MikroTikRouterLab>(lab)
{
	private const string IDENTITY = "CHR";

	private const string IDENTITY_PRINT = "/system identity print";

	private const string INTERFACES = "/interface print terse without-paging";

	private const string INTERFACE_BY_NAME = "/interface print terse without-paging where name=";

	private const string MISSING_ARGUMENT = "/ip address add address=1.2.3.4";

	private const string ADDRESS_LISTING = "/ip address print terse without-paging where address=1.2.3.4/32";

	private const string BOGUS_TEXT = "bad command name bogus (line 1 column 2)";

	private const string TEMPLATE_BRIDGE = "nt-live-tpl";

	private const string NO_TEMPLATE_TEXT = "No template matches the platform and the command.";

	// A line that is no part of any listing: the parse of it fails and names the template that the command reaches.
	private const string NOT_A_LISTING = "zzz not a listing";

	private static readonly TimeSpan _stateSettles = TimeSpan.FromSeconds(10);

	private static readonly TimeSpan _runBeforeCancel = TimeSpan.FromSeconds(2);

	private static readonly ConfigOptions _send = new();

	private static readonly TimeSpan _templateRunLimit = TimeSpan.FromSeconds(240);

	// The output parser of a container that uses TextExtract with the default templates of the umbrella package: the MikroTik templates are in the MikroTik package, not in the bundle of the engine, and the pack is served while the MikroTik driver is registered.
	private static readonly Lazy<ICliOutputParser> _parser = new(static () =>
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddEveryTemplate());
		return services.BuildServiceProvider().GetRequiredService<ICliOutputParser>();
	});

	/// <summary>Gets the output parser that the rows give their sessions.</summary>
	/// <value>The parser.</value>
	internal static ICliOutputParser Parser => _parser.Value;

	/// <summary>Gets the configuration normalizer that the rows apply to an export: the one of a container with the default drivers, which holds the rules of the MikroTik package (a normalizer made with its public constructor does not).</summary>
	/// <value>The normalizer.</value>
	internal static ConfigNormalizer Normalizer => TestNormalizers.Default;

	/// <inheritdoc/>
	private protected override string ShowPattern => @"(?m)^\s*version:\s+7\.\d+";

	/// <inheritdoc/>
	private protected override string OperationalPrompt => PromptOf(IDENTITY);

	/// <inheritdoc/>
	private protected override string LongCommand => "/ping 127.0.0.1";

	/// <inheritdoc/>
	private protected override RejectedSend Rejected =>
		new(
			["/interface bridge add name=nt-live-rej-a", "/nt-live-bogus", "/interface bridge add name=nt-live-rej-b"],
			1,
			"bad command name nt-live-bogus",
			_send,
			new RestoreSend(["/interface bridge remove [find name=nt-live-rej-a]"], _send));

	/// <summary>
	/// Records the fixture of the MikroTik RouterOS platform when the record switch is on: the scenario of the platform runs on this node through the recording decorator, and the scrubbed transcript and the results of the run are written to the directory that
	/// <c>NETTILLER_IT_RECORD</c> names, after the replay of the transcript has given the same results. Without the switch the test skips and writes nothing.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Record_TheScrubbedFixture_WhenTheRecordSwitchIsOn()
	{
		// Arrange
		string directory = FixtureRecorder.RequireSwitch();
		RouterNode router = await Lab.RequireAsync();
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		string transcript = await FixtureRecorder.RecordAsync(RecordedPlatforms.MikroTik, router, directory, limit.Token);

		// Assert
		Assert.True(File.Exists(transcript));
	}

	/// <summary>
	/// Verifies the login and the version on the real node: <c>/system resource print</c> through the client names RouterOS 7 (the version of the image when it is the default one) on a MikroTik platform, and
	/// the session reports the prompt of the router.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SystemResource_Print_ReportsRouterOs7AndTheVersionOfTheImage()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult result = await live.Client.SendCommandAsync(router.Target, "/system resource print", null, limit.Token);
		Match version = VersionField().Match(result.Output);
		Note($"{router.Image}: `version:` {version.Groups["version"].Value}");

		// Assert
		Assert.True(version.Success, "The output of `/system resource print` has no `version:` line.");
		Assert.Contains(MikroTikRouterLab.ExpectedVersion, version.Groups["version"].Value, StringComparison.Ordinal);
		Assert.Matches(@"(?m)^\s*platform:\s+MikroTik\s*$", result.Output);
		Assert.Equal(OperationalPrompt, result.Prompt);
	}

	/// <summary>Verifies the identity on the real node: <c>/system identity print</c> reports the name that the brackets of the prompt show.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Identity_Print_ReportsTheNameThatTheBracketsOfThePromptShow()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult result = await live.Client.SendCommandAsync(router.Target, IDENTITY_PRINT, null, limit.Token);

		// Assert
		Assert.Equal(IDENTITY, IdentityName(result.Output));
		Assert.Equal(PromptOf(IdentityName(result.Output)), result.Prompt);
	}

	/// <summary>
	/// Verifies a change of the identity sent as a command: the reply to <c>/system identity set</c> ends at the prompt of the new name, the next command is read at that prompt too, and setting the old name
	/// brings the old prompt back. The identity is put back in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Identity_SetAsACommand_ChangesThePromptAtOnceAndBack()
	{
		// Arrange
		const string CHANGED = "nt-live-ident";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		string original = string.Empty;
		CommandResult set;
		CommandResult named;
		CommandResult back;
		CommandResult again;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				original = IdentityName((await session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token)).Output);
				set = await session.SendCommandAsync($"/system identity set name={CHANGED}", null, limit.Token);
				named = await session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token);
				back = await session.SendCommandAsync($"/system identity set name={original}", null, limit.Token);
				again = await session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, original.Length == 0 ? null : new RestoreSend([$"/system identity set name={original}"], _send));
		}

		// Assert
		Assert.Equal(PromptOf(CHANGED), set.Prompt);
		Assert.Equal(CHANGED, IdentityName(named.Output));
		Assert.Equal(PromptOf(CHANGED), named.Prompt);
		Assert.Equal(PromptOf(original), back.Prompt);
		Assert.Equal(original, IdentityName(again.Output));
		Assert.Equal(PromptOf(original), again.Prompt);
	}

	/// <summary>
	/// Verifies a change of the identity sent as a configuration line: the lines after it are read at the prompt of the new name, all four lines are written, and the session reads the old name at the old
	/// prompt after the last line sets it back. The router is put back in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Identity_SetAsAConfigurationLine_IsFollowedByLinesReadAtTheNewPrompt()
	{
		// Arrange
		const string CHANGED = "nt-live-ident-cfg";
		const string BRIDGE = "nt-live-id-br";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		string original = string.Empty;
		string[] lines = [];
		ConfigResult result;
		int written;
		CommandResult after;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				original = IdentityName((await session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token)).Output);
				lines = [$"/system identity set name={CHANGED}", $"/interface bridge add name={BRIDGE}", $"/interface bridge remove [find name={BRIDGE}]", $"/system identity set name={original}"];
				result = await session.SendConfigAsync(lines, _send, limit.Token);
				written = session.ConfigLinesSent;
				after = await session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, original.Length == 0 ? null : new RestoreSend([$"/system identity set name={original}", $"/interface bridge remove [find name={BRIDGE}]"], _send));
		}

		// Assert
		Assert.False(result.ErrorDetected);
		Assert.Equal(lines.Length, written);
		Assert.Equal(original, IdentityName(after.Output));
		Assert.Equal(PromptOf(original), after.Prompt);
	}

	/// <summary>
	/// Verifies the export of the real node through <c>GetConfigAsync(Running)</c>: the first line is the date header (<c># 2026-10-31 15:32:47 by RouterOS 7.23.8</c>) and the system id line follows it; the
	/// normalizer drops the header and keeps the system id line, and two exports taken a second apart, whose headers differ, are equal once normalized. The system id is different on every router, so the row
	/// asserts its place and never its value, and its failure messages carry counts and line numbers only.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Export_Running_StartsWithTheDateHeaderAndTheSystemIdLineAndTheNormalizerDropsTheHeader()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		string first;
		string second;
		DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (session)
		{
			first = await session.GetConfigAsync(ConfigSource.Running, limit.Token);
			await Task.Delay(TimeSpan.FromMilliseconds(1100), limit.Token);
			second = await session.GetConfigAsync(ConfigSource.Running, limit.Token);
		}

		string[] firstLines = LinesOf(first);
		string[] secondLines = LinesOf(second);
		int firstHeader = Array.FindIndex(firstLines, static line => line.Length > 0);
		int secondHeader = Array.FindIndex(secondLines, static line => line.Length > 0);
		string headerLine = firstHeader < 0 ? string.Empty : firstLines[firstHeader];
		string systemIdLine = firstHeader < 0 || firstHeader + 1 >= firstLines.Length ? string.Empty : firstLines[firstHeader + 1];
		string[] normalized = LinesOf(Normalizer.Normalize(first, MikroTikRouterLab.DEVICE_TYPE));
		string[] normalizedLater = LinesOf(Normalizer.Normalize(second, MikroTikRouterLab.DEVICE_TYPE));
		Note($"The export has {firstLines.Length} lines; the date header is line {firstHeader + 1} and reads `{headerLine}`.");

		// Assert
		Assert.Matches(@"^# \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} by RouterOS 7\.\d+", headerLine);
		Assert.Equal(1, firstLines.Count(static line => line.StartsWith("# system id = ", StringComparison.Ordinal)));
		Assert.Equal(firstHeader + 1, Array.FindIndex(firstLines, static line => line.StartsWith("# system id = ", StringComparison.Ordinal)));
		Assert.Equal(0, normalized.Count(static line => HeaderLine().IsMatch(line)));
		Assert.Equal(1, normalized.Count(line => string.Equals(line, systemIdLine, StringComparison.Ordinal)));
		Assert.NotEqual(headerLine, secondLines[secondHeader]);
		Assert.Equal(-1, FirstDifference(normalized, normalizedLater));
	}

	/// <summary>
	/// Verifies a command with a <c>where</c> filter on an interface that the row creates: the filtered listing holds that interface alone, and the unfiltered listing holds it next to <c>ether1</c>, so the
	/// filter is what reduced it. The bridge is removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Where_OnALabCreatedBridge_ListsOnlyThatInterface()
	{
		// Arrange
		const string BRIDGE = "nt-live-where";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult filtered;
		CommandResult all;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				_ = await session.SendConfigAsync([$"/interface bridge add name={BRIDGE}"], _send, limit.Token);
				filtered = await session.SendCommandAsync(INTERFACE_BY_NAME + BRIDGE, null, limit.Token);
				all = await session.SendCommandAsync(INTERFACES, null, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, RemoveBridge(BRIDGE));
		}

		// Assert
		string item = Assert.Single(RouterOsListing.Items(filtered.Output));
		Assert.Equal(BRIDGE, RouterOsListing.NameOf(item));
		Assert.Contains("type=bridge", item, StringComparison.Ordinal);
		Assert.Equal(OperationalPrompt, filtered.Prompt);
		string[] names = [.. RouterOsListing.Items(all.Output).Select(static line => RouterOsListing.NameOf(line) ?? string.Empty)];
		Assert.Contains("ether1", names);
		Assert.Contains(BRIDGE, names);
	}

	/// <summary>
	/// Verifies the administrative state of a bridge that the row creates, from the flags of its line in the terse listing: running (<c>R</c>) when created, disabled (<c>X</c>, not running) after
	/// <c>/interface disable</c>, and running again after <c>/interface enable</c>. The bridge is removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PortState_OfALabCreatedBridge_FollowsDisableAndEnable()
	{
		// Arrange
		const string BRIDGE = "nt-live-pbr";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		string? created;
		string? disabled;
		string? enabled;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				_ = await session.SendConfigAsync([$"/interface bridge add name={BRIDGE}"], _send, limit.Token);
				created = await PollAsync(token => FlagsAsync(session, BRIDGE, token), static flags => flags == "R", _stateSettles, limit.Token);
				_ = await session.SendConfigAsync([$"/interface disable {BRIDGE}"], _send, limit.Token);
				disabled = await PollAsync(token => FlagsAsync(session, BRIDGE, token), static flags => flags == "X", _stateSettles, limit.Token);
				_ = await session.SendConfigAsync([$"/interface enable {BRIDGE}"], _send, limit.Token);
				enabled = await PollAsync(token => FlagsAsync(session, BRIDGE, token), static flags => flags == "R", _stateSettles, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, RemoveBridge(BRIDGE));
		}

		// Assert
		Assert.Equal("R", created);
		Assert.Equal("X", disabled);
		Assert.Equal("R", enabled);
	}

	/// <summary>
	/// Verifies the administrative state of a VLAN on a bridge that the row creates: the same flags as the bridge show after the VLAN is created, disabled and enabled. The VLAN and the bridge are removed in a
	/// <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PortState_OfAVlanOnALabCreatedBridge_FollowsDisableAndEnable()
	{
		// Arrange
		const string BRIDGE = "nt-live-vbr";
		const string VLAN = "nt-live-vl";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		string? created;
		string? disabled;
		string? enabled;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				_ = await session.SendConfigAsync([$"/interface bridge add name={BRIDGE}", $"/interface vlan add name={VLAN} vlan-id=99 interface={BRIDGE}"], _send, limit.Token);
				created = await PollAsync(token => FlagsAsync(session, VLAN, token), static flags => flags == "R", _stateSettles, limit.Token);
				_ = await session.SendConfigAsync([$"/interface disable {VLAN}"], _send, limit.Token);
				disabled = await PollAsync(token => FlagsAsync(session, VLAN, token), static flags => flags == "X", _stateSettles, limit.Token);
				_ = await session.SendConfigAsync([$"/interface enable {VLAN}"], _send, limit.Token);
				enabled = await PollAsync(token => FlagsAsync(session, VLAN, token), static flags => flags == "R", _stateSettles, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend([$"/interface vlan remove [find name={VLAN}]", $"/interface bridge remove [find name={BRIDGE}]"], _send));
		}

		// Assert
		Assert.Equal("R", created);
		Assert.Equal("X", disabled);
		Assert.Equal("R", enabled);
	}

	/// <summary>Verifies that RouterOS prints nothing for an interface it does not have: the filtered listing of an unknown name is empty, with no error and the usual prompt.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task PortState_OfAnUnknownName_PrintsNothing()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult result = await live.Client.SendCommandAsync(router.Target, INTERFACE_BY_NAME + "nt-live-absent", null, limit.Token);

		// Assert
		Assert.Equal(string.Empty, result.Output.Trim());
		Assert.Equal(OperationalPrompt, result.Prompt);
	}

	/// <summary>
	/// Verifies the first shape of a failed command on the real node: <c>/bogus</c> sent as a command returns the text of the router, <c>bad command name bogus (line 1 column 2)</c>, with no exception and the
	/// usual prompt after it.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Command_Unknown_ReturnsTheDeviceTextWithoutAnException()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult result = await live.Client.SendCommandAsync(router.Target, "/bogus", null, limit.Token);

		// Assert
		Assert.Equal(BOGUS_TEXT, result.Output.Trim());
		Assert.Equal(OperationalPrompt, result.Prompt);
	}

	/// <summary>
	/// Verifies the second shape of a failed command: <c>/bogus</c> sent as a configuration line throws <see cref="DeviceConfigException"/> for line 0, with the line as the command and the text of the router as the
	/// matched error, and the session is still known to be in order.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_UnknownLine_ThrowsWithTheLineAndTheDeviceText()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		DeviceConfigException exception;
		bool shellStateKnown;
		DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (session)
		{
			exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["/bogus"], _send, limit.Token));
			shellStateKnown = session.IsShellStateKnown;
		}

		// Assert
		Assert.Equal(0, exception.LineIndex);
		Assert.Equal("/bogus", exception.Command);
		Assert.Equal(BOGUS_TEXT, exception.MatchedError);
		Assert.True(shellStateKnown);
	}

	/// <summary>
	/// Verifies that a rejected line stops the send: the line before it is on the router (and the exception says that one line is retained), the line after it is never written, and only the two lines up to the
	/// rejected one were sent. The bridge is removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_RejectedLine_LeavesTheLinesAfterItUnwritten()
	{
		// Arrange
		const string BEFORE = "nt-live-before";
		const string AFTER = "nt-live-after";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		DeviceConfigException exception;
		int written;
		string? before;
		string? after;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([$"/interface bridge add name={BEFORE}", "/bogus", $"/interface bridge add name={AFTER}"], _send, limit.Token));
				written = session.ConfigLinesSent;
				before = await FlagsAsync(session, BEFORE, limit.Token);
				after = await FlagsAsync(session, AFTER, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend([$"/interface bridge remove [find name={BEFORE}]", $"/interface bridge remove [find name={AFTER}]"], _send));
		}

		// Assert
		Assert.Equal(1, exception.LineIndex);
		Assert.Equal(1, exception.RetainedLineCount);
		Assert.Equal(2, written);
		Assert.Equal("R", before);
		Assert.Null(after);
	}

	/// <summary>
	/// Verifies that a session goes on after a rejected line: the engine judged the rejection from a complete reply, so the shell state is still known, the next command is answered at the usual prompt, and a
	/// further configuration send on the same session is applied.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Session_AfterARejectedLine_AnswersTheNextCommandAndTheNextSend()
	{
		// Arrange
		const string BRIDGE = "nt-live-reuse";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		bool shellStateKnown;
		CommandResult next;
		string? created;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["/bogus"], _send, limit.Token));
				shellStateKnown = session.IsShellStateKnown;
				next = await session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token);
				_ = await session.SendConfigAsync([$"/interface bridge add name={BRIDGE}"], _send, limit.Token);
				created = await FlagsAsync(session, BRIDGE, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, RemoveBridge(BRIDGE));
		}

		// Assert
		Assert.True(shellStateKnown);
		Assert.Equal(IDENTITY, IdentityName(next.Output));
		Assert.Equal(OperationalPrompt, next.Prompt);
		Assert.Equal("R", created);
	}

	/// <summary>
	/// Verifies what cancellation leaves behind: a <c>ping</c> that runs until it is interrupted is cancelled through its token, and the session then cannot vouch for its shell
	/// (<see cref="DeviceSession.IsShellStateKnown"/> is <see langword="false"/>) and fails a further operation, while the router has dropped the connection and answers a new session with the identity it had.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Cancel_DuringAPing_MarksTheShellUnknownAndTheRouterAnswersANewSession()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
		int before = await PollAsync(router.CountSshConnectionsAsync, static count => count == 0, _stateSettles, limit.Token);

		// Act
		bool runningWhenCancelled;
		Exception? cancelled;
		bool shellStateKnown;
		Exception? furtherOperation;
		DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (session)
		{
			Task<CommandResult> running = session.SendCommandAsync(LongCommand, null, cancel.Token);
			await Task.Delay(_runBeforeCancel, limit.Token);
			runningWhenCancelled = !running.IsCompleted;
			await cancel.CancelAsync();
			cancelled = await Record.ExceptionAsync(() => running);
			shellStateKnown = session.IsShellStateKnown;
			furtherOperation = await Record.ExceptionAsync(() => session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token));
		}

		int after = await PollAsync(router.CountSshConnectionsAsync, count => count == before, _stateSettles, limit.Token);
		CommandResult again;
		DeviceSession next = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
		await using (next)
		{
			again = await next.SendCommandAsync(IDENTITY_PRINT, null, limit.Token);
		}

		// Assert
		Assert.True(runningWhenCancelled, $"`{LongCommand}` ended by itself within {_runBeforeCancel.TotalSeconds:F0} s, so the test did not cancel a running command.");
		Assert.IsAssignableFrom<OperationCanceledException>(cancelled);
		Assert.False(shellStateKnown);
		Assert.NotNull(furtherOperation);
		Assert.Equal(before, after);
		Assert.Equal(IDENTITY, IdentityName(again.Output));
		Assert.Equal(OperationalPrompt, again.Prompt);
	}

	/// <summary>
	/// Verifies the question a command leaves open when an argument is missing, sent as a command: <c>/ip address add address=1.2.3.4</c> makes the router print <c>interface:</c> and wait on that line, the
	/// session cancels the question with Ctrl-C and fails the command with <see cref="DeviceReadException"/>, nothing is applied, the shell state is still known, and the next command is answered at the usual
	/// prompt. A stray address is removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Command_WithAMissingArgument_IsCancelledByTheSessionAndTheSessionGoesOn()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		Exception? failure;
		bool shellStateKnown;
		CommandResult next;
		CommandResult applied;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				failure = await Record.ExceptionAsync(() => session.SendCommandAsync(MISSING_ARGUMENT, null, limit.Token));
				shellStateKnown = session.IsShellStateKnown;
				next = await session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token);
				applied = await session.SendCommandAsync(ADDRESS_LISTING, null, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, RemoveAddress());
		}

		// Assert
		Assert.IsType<DeviceReadException>(failure);
		Assert.True(shellStateKnown);
		Assert.Equal(IDENTITY, IdentityName(next.Output));
		Assert.Equal(OperationalPrompt, next.Prompt);
		Assert.Equal(string.Empty, applied.Output.Trim());
	}

	/// <summary>
	/// Verifies the same question in a configuration send: the line that leaves it open is rejected with <see cref="DeviceConfigException"/> for line 0 whose matched error is the question, the line after it is never
	/// written (no bridge appears), nothing was retained, and the session goes on answering at the usual prompt. A stray address and the bridge are removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_LineWithAMissingArgument_IsRejectedAndTheNextLineIsNeverWritten()
	{
		// Arrange
		const string BRIDGE = "nt-live-never";
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		DeviceConfigException exception;
		int written;
		bool shellStateKnown;
		CommandResult next;
		string? bridge;
		CommandResult applied;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([MISSING_ARGUMENT, $"/interface bridge add name={BRIDGE}"], _send, limit.Token));
				written = session.ConfigLinesSent;
				shellStateKnown = session.IsShellStateKnown;
				next = await session.SendCommandAsync(IDENTITY_PRINT, null, limit.Token);
				bridge = await FlagsAsync(session, BRIDGE, limit.Token);
				applied = await session.SendCommandAsync(ADDRESS_LISTING, null, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, RemoveAddress());
			await RestoreAsync(router, RemoveBridge(BRIDGE));
		}

		// Assert
		Assert.Equal(0, exception.LineIndex);
		Assert.Equal(MISSING_ARGUMENT, exception.Command);
		Assert.Contains("interface:", exception.MatchedError, StringComparison.Ordinal);
		Assert.Equal(0, exception.RetainedLineCount);
		Assert.Equal(1, written);
		Assert.True(shellStateKnown);
		Assert.Equal(PromptOf(IDENTITY), next.Prompt);
		Assert.Null(bridge);
		Assert.Equal(string.Empty, applied.Output.Trim());
	}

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

	[GeneratedRegex(@"(?m)^\s*version:\s*(?<version>\S.*?)\s*$", RegexOptions.CultureInvariant)]
	private static partial Regex VersionField();

	[GeneratedRegex(@"(?m)^\s*name:\s*(?<name>\S.*?)\s*$", RegexOptions.CultureInvariant)]
	private static partial Regex IdentityField();

	[GeneratedRegex(@"^# \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} by RouterOS ", RegexOptions.CultureInvariant)]
	private static partial Regex HeaderLine();

	private static string PromptOf(string identity) => $"[{MikroTikRouterLab.USER}@{identity}] >";

	private static string IdentityName(string output) => IdentityField().Match(output) is { Success: true } name ? name.Groups["name"].Value : string.Empty;

	private static string[] LinesOf(string text) => [.. text.Split('\n').Select(static line => line.TrimEnd('\r'))];

	/// <summary>Finds the first line at which two texts differ.</summary>
	/// <param name="left">The lines of the first text.</param>
	/// <param name="right">The lines of the second text.</param>
	/// <returns>The zero-based index of the first line that differs, or the length of the shorter text when one is a prefix of the other; -1 when they are equal. The result is a number so that a failure never prints a line.</returns>
	private static int FirstDifference(string[] left, string[] right)
	{
		int common = Math.Min(left.Length, right.Length);
		for (int index = 0; index < common; index++)
		{
			if (!string.Equals(left[index], right[index], StringComparison.Ordinal))
			{
				return index;
			}
		}

		return left.Length == right.Length ? -1 : common;
	}

	private static async Task<string?> FlagsAsync(DeviceSession session, string name, CancellationToken cancellationToken) =>
		RouterOsListing.FlagsOf((await session.SendCommandAsync(INTERFACE_BY_NAME + name, null, cancellationToken)).Output, name);

	private static RestoreSend RemoveBridge(string name) => new([$"/interface bridge remove [find name={name}]"], _send);

	private static RestoreSend RemoveAddress() => new(["/ip address remove [find address=1.2.3.4/32]"], _send);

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
