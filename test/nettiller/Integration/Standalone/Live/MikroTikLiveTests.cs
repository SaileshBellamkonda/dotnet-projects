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
}
