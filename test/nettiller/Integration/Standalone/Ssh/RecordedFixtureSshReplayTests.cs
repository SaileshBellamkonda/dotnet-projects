// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The committed fixtures of the Linux and VyOS platforms replayed over a real SSH connection: the replay SSH server answers the shell from the committed transcript, the real engine and the real template engine run the scenario of the platform on a real session of the SSH transport package, and the
/// results equal the results that the live run had when the fixture was recorded. The VyOS row runs the driver of the product; the Linux row runs a driver of this class with a wider window for the prompt of the last command (see the remarks). A platform whose fixture is not committed yet skips,
/// with the reason (see <see cref="RecordedFixtures.RequireOrSkip"/>).
/// </summary>
/// <remarks>
/// <para>
/// The hermetic replay gate (<see cref="RecordedFixtureReplayTests"/>) replays the same fixtures through the replay protocol, on the manual clock and with no connection. These rows add the connection: what changes between the two is the transport package, the line pump of the server and the
/// end of the session, so a fixture that replays there and not here points at the SSH transport or at the server, not at the driver or the parser.
/// </para>
/// <para>
/// <b>The window of the Linux row.</b> Before the session writes the logout, it writes a bare Enter to ask for the prompt, unless the last prompt it read is younger than <c>ModeCheckSettle</c> of the platform on the clock of the client (200 ms by default; see <c>DriverContext.PromptIsCurrent</c>).
/// The recording of the Linux host has no such Enter: its logout follows the last prompt by 63 ms. A replay whose process pauses between the last command and the close for longer than the window (a garbage collection, or a thread that waits for a core on a busy machine) therefore writes
/// the Enter, and the server refuses it. The Enter is a latency optimisation guarded by the age of the prompt, not a rule of the protocol, so the row widens the window to the widest one a description allows (10 seconds) and keeps the test about the transport and the server, not about the speed of the machine.
/// A pause longer than that window still fails the row.
/// </para>
/// <para>
/// The window is a member of the description of the platform, and the driver of the product binds the description of its own platform in its constructor and ignores the one that the registry hands to its factory, so a description with a wider window changes nothing unless the factory builds
/// the driver from it. The row therefore replaces both, the description and the factory, with <see cref="WideWindowDriver"/>, which holds the description of the Linux platform with the wider window and nothing else. The driver of the product adds two members to the description, the text of the error of
/// a failed elevation and the command that reads the configuration of a host, and the recorded scenario of the Linux host reaches neither (it runs four commands, with no elevation and no configuration). The class of the product is covered by the hermetic gate, which replays the same Linux
/// fixture through it on the manual clock (no pause can happen there); by the scripted tests of the Linux driver (<c>LinuxSessionTests</c> and its neighbours in the test project of the drivers); and, in the Docker tier, by <c>LinuxDriverSshIntegrationTests</c> against a real OpenSSH server.
/// The row asserts that the driver of this class was built with the wider window, so that it cannot fall back to the default one unnoticed.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RecordedFixtureSshReplayTests
{
	private const string OWNER = "GoldBull.NetTiller.Integration.Standalone.Tests";

	private const int TIMEOUT_MILLISECONDS = 180_000;

	private const int WIDE_WINDOW_SECONDS = 10;

	/// <summary>Gets the platforms whose committed fixtures are replayed over SSH: Linux and VyOS.</summary>
	/// <returns>One row for each platform.</returns>
	public static TheoryData<string> Platforms() => ["linux", "vyos"];

	/// <summary>
	/// Verifies that a real session over the replay SSH server, served from the committed transcript of a platform, gives command by command the results of the live run (the output as the session cleaned it, the prompt, the failure verdict and the parsed records, written as the lines of the results
	/// file) and that the server met no write that the transcript does not expect. The Linux row also verifies that the session ran the driver with the wider window (see the remarks of the class).
	/// </summary>
	/// <param name="name">The name of the platform.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task Replay_OverTheReplaySshServer_GivesTheResultsOfTheLiveRun(string name)
	{
		// Arrange
		RecordedPlatform platform = RecordedPlatforms.Named(name);
		RecordedFixtures.RequireOrSkip(platform);
		CancellationToken ct = TestContext.Current.CancellationToken;
		SessionRecording recording = await RecordedFixtures.ReadSessionAsync(platform, ct);
		string[] live = await File.ReadAllLinesAsync(RecordedFixtures.ResultsPath(platform), ct);
		using CancellationTokenSource limit = TestTime.Bound(ct);
		await using ReplaySshServer replay = await ReplaySshServer.StartAsync(recording, ReplayMode.Tolerant, platform.Secrets, cancellationToken: ct);
		bool wideWindow = string.Equals(platform.Name, RecordedPlatforms.Linux.Name, StringComparison.Ordinal);
		ConcurrentQueue<WideWindowDriver> built = new();
		ServiceCollection services = new();
		INetTillerBuilder netTiller = services.AddNetTillerWithDefaultDrivers(options => ScriptedClient.ApplyDefaults(options, replay.Server, platform.DeviceType));
		if (wideWindow)
		{
			_ = netTiller.ConfigureDrivers(drivers => drivers.Update(
				OWNER,
				platform.DeviceType,
				definition => definition with
				{
					Platform = definition.Platform with { Timing = definition.Platform.Timing with { ModeCheckSettle = TimeSpan.FromSeconds(WIDE_WINDOW_SECONDS) } },
					Factory = descriptor =>
					{
						WideWindowDriver driver = new(descriptor);
						built.Enqueue(driver);
						return driver;
					},
				}));
		}

		_ = netTiller
			.UseSshProtocol(ssh => ScriptedClient.ApplySshDefaults(ssh, replay.Server))
			.UseTextExtractTemplates(static templates => templates.AddEveryTemplate());
		DeviceTarget target = new(ScriptedSshServer.Host, replay.Server.Port, platform.DeviceType);
		IReadOnlyList<RecordedResult>? replayed = null;
		Exception? failure;
		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(false))
		{
			// Act
			failure = await Record.ExceptionAsync(async () =>
				replayed = await provider.GetRequiredService<INetTillerClient>()
					.ExecuteAsync(target, (session, token) => RecordedScenario.RunAsync(session, platform, token), limit.Token));
		}

		await replay.DisposeAsync();

		// Assert: the window comes first, because a row that fell back to the default window fails for a reason (a pause of the process) that does not say so.
		if (wideWindow)
		{
			Assert.NotEmpty(built);
			Assert.All(built, static driver => Assert.Equal(TimeSpan.FromSeconds(WIDE_WINDOW_SECONDS), driver.ModeCheckSettle));
		}

		// The diff of a refused write comes next, because a client that was cut off fails with a connection error that does not say why.
		Assert.True(replay.Mismatches.Count == 0, string.Join("\n", replay.Mismatches));
		Assert.Null(failure);
		Assert.NotNull(replayed);
		Assert.Equal(live, RecordedScenario.ToLines(replayed));
		Assert.True(replay.Server.Errors.Count == 0, string.Join("\n", replay.Server.Errors));
	}

	/// <summary>
	/// A driver that holds the description of its platform and overrides nothing: the engine reads a platform that is all data through the description, so the driver of such a platform needs no more than the description given to its constructor.
	/// </summary>
	/// <param name="descriptor">The description of the platform, with the wider window.</param>
	private sealed class WideWindowDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor)
	{
		/// <summary>Gets the quiet window that the session of this driver reads, the one that decides whether the prompt of the last command is still current.</summary>
		/// <value>The window of the description the driver was built with.</value>
		public TimeSpan ModeCheckSettle => Descriptor.Timing.ModeCheckSettle;
	}
}
