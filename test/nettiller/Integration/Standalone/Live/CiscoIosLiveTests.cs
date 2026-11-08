// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The <c>cisco_ios</c> driver against a real Cisco IOL router (the image the user built with vrnetlab from the IOL binary of a Cisco account, deployed by containerlab), through the public client and session API only: the
/// rows every router class runs, plus the version, the export and its normalization, a command parsed by a bundled template, configuration lines that take effect at once, a failed command, and detection.
/// Written from the driver and the vendor documentation, not yet run against the image.
/// </summary>
/// <remarks>
/// <para>
/// This class is part of the opt-in Gated tier (<c>Lab=Gated</c>): CI never selects it, and without the image in the local image store every test skips with the instructions to build it (see
/// <see cref="GatedRouterLab"/>). <b>It was written from the driver and the vendor documentation and has not yet been run against the image.</b> Every statement about the device below is either derived from this
/// repository (the platform description, the driver's tests, the bundled <c>show ip interface brief</c> template and its catalog entry, the detection signature, the normalizer's patterns) or taken from the containerlab
/// pages for the kind and its default startup template, and the rest is marked as unverified.
/// </para>
/// <para>
/// Derived: the login lands at the privileged prompt <c>r1#</c> if the host name is the node name (the template's <c>hostname</c> is a template value; that it is the node name is unverified) and <c>admin</c> has privilege 15; the
/// platform has no commit model, so a configuration line takes effect when it is entered; an unknown <c>show</c> command is not an error of the engine (the rejection patterns judge configuration lines, the commit and the
/// save), so its reply is returned with the device's own text. The save (<c>write memory</c>) is not exercised: it writes the node's startup configuration, which nothing in the tier needs. Unverified: the exact wording after
/// <c>% Invalid input detected at</c>, that <c>ping vrf clab-mgmt 192.0.2.1 repeat 2147483647 timeout 3</c> keeps running for longer than two seconds (the VRF name is the one in the kind's default template), that the
/// container's connection table shows the SSH sessions (the two connection-count rows of the base class), and that the SSH server of the router answers on port 22 of the container. The rows assert the shape of the version
/// text and never a build number.
/// </para>
/// </remarks>
/// <param name="lab">The IOL lab.</param>
[Trait("Category", "Docker")]
[Trait("Category", "ContainerLab")]
[Trait("Lab", "Gated")]
[Collection(RouterLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CiscoIosLiveTests(IolRouterLab lab) : RouterLiveTests<IolRouterLab>(lab)
{
	private static readonly ConfigNormalizer _normalizer = TestNormalizers.Default;

	private const string REJECT_LOOPBACK = "Loopback99";

	private const string TEMPLATE_LOOPBACK = "Loopback96";

	private const string IMMEDIATE_LOOPBACK = "Loopback95";

	private const string TEMPLATE_ADDRESS = "192.0.2.96";

	private static readonly ConfigOptions _send = new();

	/// <inheritdoc/>
	private protected override string ShowPattern => @"Cisco IOS( XE)? Software";

	/// <inheritdoc/>
	private protected override string OperationalPrompt => $"{RouterLab.NODE}#";

	/// <inheritdoc/>
	private protected override string LongCommand => $"ping vrf {IolRouterLab.MGMT_VRF} 192.0.2.1 repeat 2147483647 timeout 3";

	/// <inheritdoc/>
	private protected override RejectedSend Rejected =>
		new([$"interface {REJECT_LOOPBACK}", "nt-live-bogus", "description nt-live-never-sent"], 1, "% Invalid input detected at", _send, new RestoreSend([$"no interface {REJECT_LOOPBACK}"], _send));

	/// <summary>
	/// Verifies the version on the real node: <c>show version</c> through the client names IOS (or IOS XE) and a version number, and the session reports the privileged prompt of the node. The row asserts the shape of the
	/// version (digits and a point) and never the release or the build.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ShowVersion_NamesIosAndAVersionNumber()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult result = await live.Client.SendCommandAsync(router.Target, "show version", null, limit.Token);
		Match version = VersionNumber().Match(result.Output);
		Note($"{router.Image}: `Version` {version.Groups["version"].Value}");

		// Assert
		Assert.Matches(ShowPattern, result.Output);
		Assert.True(version.Success, "The output of `show version` has no `Version <number>.<number>`.");
		Assert.Equal(OperationalPrompt, result.Prompt);
	}

	/// <summary>
	/// Verifies the export of the real node through <c>GetConfigAsync(Running)</c>: the normalizer leaves the host name of the node and none of the volatile lines of IOS (the progress message, the size of the configuration,
	/// the time of the last change), and two exports taken a moment apart are equal once normalized. The export holds the secret of the <c>admin</c> user, so the failure messages carry counts and line numbers and never a
	/// line of the configuration.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Export_Running_HoldsTheHostNameAndTheNormalizerMakesTwoReadsEqual()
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

		string[] normalized = ExportLines.Of(_normalizer.Normalize(first, IolRouterLab.DEVICE_TYPE));
		string[] normalizedLater = ExportLines.Of(_normalizer.Normalize(second, IolRouterLab.DEVICE_TYPE));
		Note($"The export has {ExportLines.Of(first).Length} lines, {normalized.Length} after normalization.");

		// Assert
		Assert.Equal(1, normalized.Count(static line => string.Equals(line, $"hostname {RouterLab.NODE}", StringComparison.Ordinal)));
		Assert.Equal(0, normalized.Count(static line => VolatileLine().IsMatch(line)));
		Assert.Equal(-1, ExportLines.FirstDifference(normalized, normalizedLater));
	}

	/// <summary>
	/// Verifies a command read through a bundled template on the real node: <c>show ip interface brief</c> reaches the <c>cisco_ios_show_ip_interface_brief</c> template. The row creates a loopback with an address
	/// of its own (the documentation range), reads the listing, and asserts the record of that loopback and nothing about the other interfaces, whose number and state differ per image. The loopback is removed in a
	/// <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Parse_ShowIpInterfaceBrief_ReturnsTheRecordOfALabCreatedLoopback()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult result;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(GatedRouterLab.WithOutputParser(router.Node.Connection), limit.Token);
			await using (session)
			{
				_ = await session.SendConfigAsync([$"interface {TEMPLATE_LOOPBACK}", $"ip address {TEMPLATE_ADDRESS} 255.255.255.255"], _send, limit.Token);
				result = await session.SendCommandAsync("show ip interface brief", new CommandOptions { ParseOutput = true }, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend([$"no interface {TEMPLATE_LOOPBACK}"], _send));
		}

		// Assert
		Assert.True(result.ParseError is null, $"`show ip interface brief` was not parsed: {result.ParseError}");
		Assert.NotNull(result.Parsed);
		IReadOnlyDictionary<string, string> record = Assert.Single(result.Parsed, static record => string.Equals(record.Values["interface"], TEMPLATE_LOOPBACK, StringComparison.OrdinalIgnoreCase)).Values;
		Assert.Equal(TEMPLATE_ADDRESS, record["ip_address"]);
		Assert.Equal("up", record["status"]);
		Assert.Equal("up", record["proto"]);
	}

	/// <summary>
	/// Verifies the commit model of the platform on the real node: the driver declares none, so the lines of a send take effect as they are entered. The running configuration read back in the same session holds the
	/// description, the session is back at the privileged prompt (a configuration prompt would carry <c>(config)</c>), and nothing was committed on the caller's behalf. The loopback is removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_Lines_TakeEffectAtOnceAndTheSessionIsBackAtThePrivilegedPrompt()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		ConfigResult sent;
		CommandResult read;
		try
		{
			DeviceSession session = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (session)
			{
				sent = await session.SendConfigAsync([$"interface {IMMEDIATE_LOOPBACK}", "description nt-live-immediate"], _send, limit.Token);
				read = await session.SendCommandAsync($"show running-config interface {IMMEDIATE_LOOPBACK}", null, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend([$"no interface {IMMEDIATE_LOOPBACK}"], _send));
		}

		// Assert
		Assert.False(sent.ErrorDetected);
		Assert.Contains("description nt-live-immediate", read.Output, StringComparison.Ordinal);
		Assert.Equal(OperationalPrompt, read.Prompt);
	}

	/// <summary>
	/// Verifies the first shape of a failed command on the real node: an unknown <c>show</c> command sent as a command returns the device's own text, <c>% Invalid input detected at</c>, with no exception and the usual
	/// prompt after it (the engine judges configuration lines, not commands).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Command_Unknown_ReturnsTheDeviceTextWithoutAnException()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult result = await live.Client.SendCommandAsync(router.Target, "show nt-live-bogus", null, limit.Token);

		// Assert
		Assert.Contains("% Invalid input detected at", result.Output, StringComparison.Ordinal);
		Assert.Equal(OperationalPrompt, result.Prompt);
	}

	/// <summary>
	/// Verifies detection on the real node, with no device type in the target or the options: the <c>cisco_ios</c> signature (the IOS or IOS XE banner in <c>show version</c>) makes it the best match.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DetectCiscoIos_OnARealNodeWithoutAHint_FindsCiscoIos()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router.Node, withDeviceType: false);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		Stopwatch stopwatch = Stopwatch.StartNew();
		DeviceTypeDetectionResult result = await live.Client.DetectDeviceTypeAsync(router.UntypedTarget, null, limit.Token);
		Note($"Detection took {stopwatch.Elapsed.TotalSeconds:F1} s: {string.Join(", ", result.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"))}");

		// Assert
		Assert.Equal(IolRouterLab.DEVICE_TYPE, result.BestMatch);
	}

	[GeneratedRegex(@"\bVersion\s+(?<version>\d+\.\d+\S*)", RegexOptions.CultureInvariant)]
	private static partial Regex VersionNumber();

	[GeneratedRegex(@"^\s*(?:Building configuration\.\.\.|Current configuration\s*:|! Last configuration change at|! No configuration change since last restart)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
	private static partial Regex VolatileLine();
}
