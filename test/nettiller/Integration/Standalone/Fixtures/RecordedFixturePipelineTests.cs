// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The whole recording pipeline with no device and no Docker: the Linux scenario is recorded from the in-process scripted SSH server through the recording decorator into a temporary folder, the transcript is scrubbed and checked, and the fixture that came out is replayed through the
/// real driver and the real template engine and gives the results that were written.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RecordedFixturePipelineTests
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	/// <summary>
	/// Verifies that the scripted Linux server is recorded into a clean fixture (the name of its host is taken out of the prompt and the output, the loopback interface is parsed by the Linux template, no check has a problem) and that replaying the fixture through the
	/// driver gives, line for line, the results file that the recording wrote.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Record_ThenReplay_AScriptedLinuxServer_WritesACleanFixtureThatReplaysToTheSameResults()
	{
		// Arrange
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordedPlatform platform = RecordedPlatforms.Linux;
		await using ScriptedSshServer server = await DeviceScenarios.For("linux").StartServerAsync(customize: ScriptLinuxHost, cancellationToken: ct);
		SshTarget target = new(ScriptedSshServer.Host, server.Port, ScriptedCredentials.USER, ScriptedCredentials.PASSWORD, null, "linux", ScriptedSshServer.HostKeyFingerprintSha256, SshTargetSource.Container, false, "scripted server");
		string folder = Directory.CreateTempSubdirectory("nettiller-pipeline-test-").FullName;
		try
		{
			// Act
			string transcript = await FixtureRecorder.RecordAsync(platform, target, folder, ct);
			SessionRecording recording = await RecordedFixtures.ReadSessionAsync(platform, ct, folder);
			IReadOnlyList<RecordedResult> recorded = RecordedFixtures.ReadResults(platform, folder);
			IReadOnlyList<RecordedResult> replayed = await FixtureReplay.RunAsync(platform, recording, ct);

			// Assert
			Assert.Equal(RecordedFixtures.SessionPath(platform, folder), transcript);
			Assert.Equal(["lab-host", "Linux", "live-tier"], recorded.Take(3).Select(static result => result.Output.Trim()));
			Assert.DoesNotContain("linux01", string.Concat(recording.Entries.Select(static entry => entry.Text)), StringComparison.Ordinal);
			RecordedRecord loopback = Assert.Single(recorded[3].Parsed!);
			Assert.Contains(loopback.Values, static pair => pair.Value == "lo");
			Assert.Empty(FixtureChecks.Problems(platform, recording, recorded));
			Assert.Equal(await File.ReadAllLinesAsync(RecordedFixtures.ResultsPath(platform, folder), ct), RecordedScenario.ToLines(replayed));
		}
		finally
		{
			Directory.Delete(folder, recursive: true);
		}
	}

	// What the scenario of the Linux platform asks, answered the way a Linux host answers it; the name of the host (linux01) is the one the script prints in its prompt.
	private static void ScriptLinuxHost(ScriptedDevice device)
	{
		device.Outputs["hostname"] = ["linux01"];
		device.Outputs["uname"] = ["Linux"];
		device.Outputs["echo live-tier"] = ["live-tier"];
		device.Outputs["ip address show lo"] =
		[
			"1: lo: <LOOPBACK,UP,LOWER_UP> mtu 65536 qdisc noqueue state UNKNOWN group default qlen 1000",
			"    link/loopback 00:00:00:00:00:00 brd 00:00:00:00:00:00",
			"    inet 127.0.0.1/8 scope host lo",
			"       valid_lft forever preferred_lft forever",
			"    inet6 ::1/128 scope host noprefixroute",
			"       valid_lft forever preferred_lft forever",
		];
	}
}
