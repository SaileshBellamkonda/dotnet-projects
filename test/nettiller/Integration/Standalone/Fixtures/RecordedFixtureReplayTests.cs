// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The hermetic replay gate: every committed fixture is replayed through the real driver of its platform and the real template engine (no device, no Docker, the manual clock), and the results of the scenario equal the results that the live run had when the fixture was recorded.
/// A platform whose fixture is not committed yet skips, with the reason (see <see cref="RecordedFixtures.RequireOrSkip"/>).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RecordedFixtureReplayTests
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	/// <summary>Gets the names of the recorded platforms.</summary>
	/// <returns>One row for each platform.</returns>
	public static TheoryData<string> Platforms() => [.. RecordedPlatforms.All.Select(static platform => platform.Name)];

	/// <summary>
	/// Verifies that the replay of the committed transcript of a platform gives, command by command, the results of the live run: the output as the session cleaned it, the prompt, the failure verdict, and the records that the template parsed, written as the lines of the results file.
	/// A change of the driver, of the session or of a template that changes what a command returns turns this test red.
	/// </summary>
	/// <param name="name">The name of the platform.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task Replay_OfTheCommittedFixture_GivesTheResultsOfTheLiveRun(string name)
	{
		// Arrange
		RecordedPlatform platform = RecordedPlatforms.Named(name);
		RecordedFixtures.RequireOrSkip(platform);
		CancellationToken ct = TestContext.Current.CancellationToken;
		SessionRecording recording = await RecordedFixtures.ReadSessionAsync(platform, ct);
		string[] live = await File.ReadAllLinesAsync(RecordedFixtures.ResultsPath(platform), ct);
		using CancellationTokenSource limit = TestTime.Bound(ct);

		// Act
		IReadOnlyList<RecordedResult> replayed = await FixtureReplay.RunAsync(platform, recording, limit.Token);

		// Assert
		Assert.Equal(live, RecordedScenario.ToLines(replayed));
	}
}
