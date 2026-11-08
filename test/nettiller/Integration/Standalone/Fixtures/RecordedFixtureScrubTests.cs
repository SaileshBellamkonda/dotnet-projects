// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The scan of the committed fixtures: no system id, serial number, hardware identifier, MAC address, host key, private address, last-login line, secret value or lab password is left in the transcript or in the results of any platform, and the configuration rules of the secret
/// masker change nothing in the text the device sent. A platform whose fixture is not committed yet skips, with the reason (see <see cref="RecordedFixtures.RequireOrSkip"/>).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RecordedFixtureScrubTests
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	/// <summary>Gets the names of the recorded platforms.</summary>
	/// <returns>One row for each platform.</returns>
	public static TheoryData<string> Platforms() => [.. RecordedPlatforms.All.Select(static platform => platform.Name)];

	/// <summary>
	/// Verifies that the committed transcript and results of a platform pass every check of <see cref="FixtureChecks"/>: the fixed session id, no value for a scrub rule to replace in what the device sent, what the session wrote or the results, no secret literal of the lab login (both
	/// masks, <c>********</c> and <c>&lt;redacted&gt;</c>, are accepted), and no change by the configuration rules of the secret masker over the joined text the device sent.
	/// </summary>
	/// <param name="name">The name of the platform.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task Fixture_OfAPlatform_HoldsNothingForTheScrubRulesAndTheMaskerToChange(string name)
	{
		// Arrange
		RecordedPlatform platform = RecordedPlatforms.Named(name);
		RecordedFixtures.RequireOrSkip(platform);
		SessionRecording recording = await RecordedFixtures.ReadSessionAsync(platform, TestContext.Current.CancellationToken);
		IReadOnlyList<RecordedResult> results = RecordedFixtures.ReadResults(platform);

		// Act
		IReadOnlyList<string> problems = FixtureChecks.Problems(platform, recording, results);

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies that the results file of a platform is canonical and complete: it holds one line for each command of the scenario, in order, and writing the results it holds gives its own lines back, so a replay is compared with the live run as text.
	/// </summary>
	/// <param name="name">The name of the platform.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(Platforms))]
	public async Task Results_OfAPlatform_HoldOneCanonicalLineForEachCommand(string name)
	{
		// Arrange
		RecordedPlatform platform = RecordedPlatforms.Named(name);
		RecordedFixtures.RequireOrSkip(platform);

		// Act
		string[] lines = await File.ReadAllLinesAsync(RecordedFixtures.ResultsPath(platform), TestContext.Current.CancellationToken);
		IReadOnlyList<RecordedResult> results = RecordedScenario.FromLines(lines);

		// Assert
		Assert.Equal(platform.Commands.Select(static step => step.Command), results.Select(static result => result.Command));
		Assert.Equal(lines, RecordedScenario.ToLines(results));
	}
}
