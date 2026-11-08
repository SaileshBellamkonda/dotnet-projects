// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The checks that a fixture of a platform has to pass before it is committed and for as long as it stays committed: the recorder runs them on what it is about to write, and the scan of the committed fixtures runs them on what is in the repository.
/// </summary>
/// <remarks>
/// A problem is a fixed sentence that names the part of the fixture and the rule, and never quotes the fixture, so a failing check cannot leak the text it found.
/// </remarks>
internal static class FixtureChecks
{
	/// <summary>Checks the transcript and the results of a platform.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="recording">The transcript.</param>
	/// <param name="results">The results of the live run.</param>
	/// <returns>The problems: the header does not carry the fixed session id; a scrub rule still finds a system id, serial number, hardware identifier, MAC address, host key, private address, last-login line or secret value in the text the device sent, the text the session wrote or the results; a secret
	/// literal of the lab login is still there; the configuration rules of the secret masker (<see cref="SecretMasker.MaskConfig"/>) change the text the device sent. Empty when the fixture is clean.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> Problems(RecordedPlatform platform, SessionRecording recording, IReadOnlyList<RecordedResult> results)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(recording);
		ArgumentNullException.ThrowIfNull(results);

		FixtureScrubber scrubber = new();
		SecretMasker masker = new(platform.Secrets);
		List<string> problems = [];
		if (recording.Session.SessionId != RecordedFixtures.SessionId(platform.Name))
		{
			problems.Add("The header does not carry the fixed session id of the platform.");
		}

		string reads = string.Concat(recording.Entries.Where(static entry => entry.Direction == TranscriptDirection.Read).Select(static entry => entry.Text));
		string writes = string.Concat(recording.Entries.Where(static entry => entry.Direction == TranscriptDirection.Write).Select(static entry => entry.Text));
		string resultText = string.Join('\n', RecordedScenario.Texts(results));
		Scan("The text the device sent", reads, scrubber, masker, problems);
		Scan("The text the session wrote", writes, scrubber, masker, problems);
		Scan("The results of the live run", resultText, scrubber, masker, problems);
		if (!string.Equals(masker.MaskConfig(reads), reads, StringComparison.Ordinal))
		{
			problems.Add("The text the device sent is changed by the configuration rules of the secret masker.");
		}

		return problems;
	}

	private static void Scan(string part, string text, FixtureScrubber scrubber, SecretMasker masker, List<string> problems)
	{
		foreach (string rule in scrubber.Findings(text))
		{
			problems.Add($"{part} still holds text that the rule '{rule}' replaces.");
		}

		if (masker.ContainsSecret(text))
		{
			problems.Add($"{part} still holds a secret literal of the lab login.");
		}
	}
}
