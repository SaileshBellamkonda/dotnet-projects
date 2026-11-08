// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The <c>arista_eos</c> driver against a real Arista cEOS node (the image the user imported from the cEOS-lab archive, deployed by containerlab), through the public client and session API only: the rows every router
/// class runs, plus the version, the export and its normalization, a command parsed by a template of the Arista pack, a named configuration session that is committed and one that is aborted, a failed command, and detection.
/// Written from the driver and the vendor documentation, not yet run against the image.
/// </summary>
/// <remarks>
/// <para>
/// This class is part of the opt-in Gated tier (<c>Lab=Gated</c>): CI never selects it, and without the image in the local image store every test skips with the instructions to import it (see
/// <see cref="GatedRouterLab"/>). <b>It was written from the driver and the vendor documentation and has not yet been run against the image.</b> Every statement about the device below is either derived from this
/// repository (the platform description, the driver's tests, the <c>show hostname</c> template of the Arista pack and its catalog entry, the detection signature) or taken from the containerlab pages for the kind, and the rest is
/// marked as unverified.
/// </para>
/// <para>
/// Derived: the login lands at the privileged prompt <c>r1#</c> (the kind's default startup configuration sets the host name to the node name and gives <c>admin</c> privilege 15); the driver has no commit model of its own, so a
/// named configuration session (<see cref="ConfigOptions.ConfigModeCommand"/>) is applied by a <c>commit</c> line last in the lines and discarded by an <c>abort</c> line, either of which ends the session;
/// an unknown <c>show</c> command is not an error of the engine (the rejection patterns judge configuration lines, the commit and the save), so its reply is returned with the device's own text. Unverified: the exact
/// wording after <c>% Invalid input</c>, that <c>ping 127.0.0.1 repeat 100000</c> runs for longer than two seconds, that the container's connection table shows the SSH sessions (the two connection-count rows of the
/// base class), and that <c>show hostname</c> prints the two lines the template expects. The rows assert the shape of the version text and never a build number.
/// </para>
/// </remarks>
/// <param name="lab">The cEOS lab.</param>
[Trait("Category", "Docker")]
[Trait("Category", "ContainerLab")]
[Trait("Lab", "Gated")]
[Collection(RouterLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class AristaEosLiveTests(CeosRouterLab lab) : RouterLiveTests<CeosRouterLab>(lab)
{
	// The normalizer of a container with the default drivers: the volatile-line rules of the EOS config family belong to the Arista package, which a normalizer made with its public constructor does not know.
	private static readonly ConfigNormalizer _normalizer = TestNormalizers.Default;

	private const string REJECT_LOOPBACK = "Loopback99";

	private const string COMMIT_LOOPBACK = "Loopback98";

	private const string ABORT_LOOPBACK = "Loopback97";

	private static readonly ConfigOptions _send = new();

	/// <inheritdoc/>
	private protected override string ShowPattern => @"(?m)^Software image version:\s+\d+\.\d+";

	/// <inheritdoc/>
	private protected override string OperationalPrompt => $"{RouterLab.NODE}#";

	/// <inheritdoc/>
	private protected override string LongCommand => "ping 127.0.0.1 repeat 100000";

	/// <inheritdoc/>
	private protected override RejectedSend Rejected =>
		new([$"interface {REJECT_LOOPBACK}", "nt-live-bogus", "description nt-live-never-sent"], 1, "% Invalid input", _send, new RestoreSend([$"no interface {REJECT_LOOPBACK}"], _send));

	/// <summary>
	/// Verifies the version on the real node: <c>show version</c> through the client names the vendor and a software image version, and the session reports the privileged prompt of the node. The row asserts the
	/// shape of the version (digits and a point) and never the release or the build.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ShowVersion_NamesAristaAndASoftwareImageVersion()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult result = await live.Client.SendCommandAsync(router.Target, "show version", null, limit.Token);
		Match version = ImageVersion().Match(result.Output);
		Note($"{router.Image}: `Software image version:` {version.Groups["version"].Value}");

		// Assert
		Assert.True(version.Success, "The output of `show version` has no `Software image version:` line.");
		Assert.Contains("Arista", result.Output, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(OperationalPrompt, result.Prompt);
	}

	/// <summary>
	/// Verifies the export of the real node through <c>GetConfigAsync(Running)</c>: the normalizer leaves the host name of the node and no header comment that repeats the command or the time of the read, and two exports
	/// taken a moment apart are equal once normalized. The export holds password hashes, so the failure messages carry counts and line numbers and never a line of the configuration.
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

		string[] normalized = ExportLines.Of(_normalizer.Normalize(first, CeosRouterLab.DEVICE_TYPE));
		string[] normalizedLater = ExportLines.Of(_normalizer.Normalize(second, CeosRouterLab.DEVICE_TYPE));
		Note($"The export has {ExportLines.Of(first).Length} lines, {normalized.Length} after normalization.");

		// Assert
		Assert.Equal(1, normalized.Count(static line => string.Equals(line, $"hostname {RouterLab.NODE}", StringComparison.Ordinal)));
		Assert.Equal(0, normalized.Count(static line => VolatileHeader().IsMatch(line)));
		Assert.Equal(-1, ExportLines.FirstDifference(normalized, normalizedLater));
	}

	/// <summary>
	/// Verifies a command read through a template of the Arista pack on the real node: <c>show hostname</c> reaches the <c>arista_eos_show_hostname</c> template, which parses to one record whose host name is the name of the node,
	/// the name the lab gives it.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Parse_ShowHostname_ReturnsTheNameOfTheNodeThroughTheTemplateOfThePack()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);

		// Act
		CommandResult result;
		DeviceSession session = await live.Factory.ConnectAsync(GatedRouterLab.WithOutputParser(router.Node.Connection), limit.Token);
		await using (session)
		{
			result = await session.SendCommandAsync("show hostname", new CommandOptions { ParseOutput = true }, limit.Token);
		}

		// Assert
		Assert.True(result.ParseError is null, $"`show hostname` was not parsed: {result.ParseError}");
		Assert.NotNull(result.Parsed);
		Assert.Equal(RouterLab.NODE, Assert.Single(result.Parsed).Values["hostname"]);
	}

	/// <summary>
	/// Verifies a named configuration session that is committed: the lines are held by the session, the <c>commit</c> line last applies them and ends the session, the running configuration then holds the line, and the
	/// session is back at the plain privileged prompt (a session left pending would show its name in the prompt). The loopback is removed in a <see langword="finally"/> block.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ConfigSession_WithACommitLine_AppliesTheLinesAndLeavesNoSessionPending()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		ConfigOptions session = new() { ConfigModeCommand = "configure session nt-live-commit" };

		// Act
		ConfigResult sent;
		CommandResult read;
		try
		{
			DeviceSession device = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (device)
			{
				sent = await device.SendConfigAsync([$"interface {COMMIT_LOOPBACK}", "description nt-live-session", "commit"], session, limit.Token);
				read = await device.SendCommandAsync($"show running-config interfaces {COMMIT_LOOPBACK}", null, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend([$"no interface {COMMIT_LOOPBACK}"], _send));
		}

		// Assert
		Assert.False(sent.ErrorDetected);
		Assert.Contains("description nt-live-session", read.Output, StringComparison.Ordinal);
		Assert.Equal(OperationalPrompt, read.Prompt);
	}

	/// <summary>
	/// Verifies a named configuration session that is aborted: the <c>abort</c> line last discards the lines and ends the session, so the running configuration never holds the description and the session is back at
	/// the plain privileged prompt. The loopback is removed in a <see langword="finally"/> block in case the session did create it.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ConfigSession_WithAnAbortLine_DiscardsTheLines()
	{
		// Arrange
		RouterNode router = await Lab.RequireAsync();
		using RouterClient live = RouterClient.Create(router);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, CallLimit);
		ConfigOptions session = new() { ConfigModeCommand = "configure session nt-live-abort" };

		// Act
		CommandResult read;
		try
		{
			DeviceSession device = await live.Factory.ConnectAsync(router.Node.Connection, limit.Token);
			await using (device)
			{
				_ = await device.SendConfigAsync([$"interface {ABORT_LOOPBACK}", "description nt-live-abort", "abort"], session, limit.Token);
				read = await device.SendCommandAsync("show running-config", null, limit.Token);
			}
		}
		finally
		{
			await RestoreAsync(router, new RestoreSend([$"no interface {ABORT_LOOPBACK}"], _send));
		}

		// Assert
		Assert.DoesNotContain("nt-live-abort", read.Output, StringComparison.Ordinal);
		Assert.Equal(OperationalPrompt, read.Prompt);
	}

	/// <summary>
	/// Verifies the first shape of a failed command on the real node: an unknown <c>show</c> command sent as a command returns the device's own text, <c>% Invalid input</c>, with no exception and the usual prompt after
	/// it (the engine judges configuration lines, not commands).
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
		Assert.Contains("% Invalid input", result.Output, StringComparison.Ordinal);
		Assert.Equal(OperationalPrompt, result.Prompt);
	}

	/// <summary>
	/// Verifies detection on the real node, with no device type in the target or the options: the <c>arista_eos</c> signature (the vendor name in <c>show version</c>) makes it the best match.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DetectAristaEos_OnARealNodeWithoutAHint_FindsAristaEos()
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
		Assert.Equal(CeosRouterLab.DEVICE_TYPE, result.BestMatch);
	}

	[GeneratedRegex(@"(?m)^Software image version:\s*(?<version>\S.*?)\s*$", RegexOptions.CultureInvariant)]
	private static partial Regex ImageVersion();

	[GeneratedRegex(@"^\s*!\s*(?:Command|Time):", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
	private static partial Regex VolatileHeader();
}
