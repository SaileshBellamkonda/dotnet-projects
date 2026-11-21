// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Consumer;

namespace GoldBull.NetTiller.Testing.Chaos;

/// <content>The scenarios in which a secret arrives in pieces.</content>
public sealed partial class ChaosScenarioTests
{
	// The password of the host: longer than eight characters, so the scrubber masks it wherever it occurs.
	private const string PASSWORD = "hunter2-xk9Qw";

	/// <summary>
	/// Provokes a device that echoes a secret in two pieces, with the cut at every position of the secret, the two ends included (no character of it in the first piece, and all of it). Documented (section 17.1, secrets live in one set per session): "every text that can reach
	/// a transcript or an exception property is scrubbed by it first ... a secret split across two reads is masked whole", and the stream scrubber releases no fragment. The command line holds the password, so the device echoes it; the fault cuts the answer at the position and
	/// holds the last piece for 100 ms of the manual clock. Whatever the position, the transcript that the engine handed to the store holds the mask once, in place of the secret, ends in the echo with the mask and the prompt, and holds no piece of the secret of four characters
	/// or more in any entry, read or written.
	/// </summary>
	/// <param name="cut">How many characters of the secret arrive in the first piece.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	[InlineData(7)]
	[InlineData(8)]
	[InlineData(9)]
	[InlineData(10)]
	[InlineData(11)]
	[InlineData(12)]
	[InlineData(13)]
	public async Task Secret_EchoedInTwoPieces_IsMaskedWhole_WhereverTheCutFalls(int cut)
	{
		// Arrange
		string line = "show " + PASSWORD;
		string answer = line + "\r\n" + LabHost.DEVICE_HOST + ">";
		int tail = answer.Length - (answer.IndexOf(PASSWORD, StringComparison.Ordinal) + cut);
		ChaosTranscriptSink sink = new();
		(ServiceProvider provider, _) = Host(FaultPlan.Empty.SplitPrompt(line, tail, TimeSpan.FromMilliseconds(100)), static options => options.Password = PASSWORD, sink);

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(ChaosHost.Target(), line, cancellationToken: TestContext.Current.CancellationToken);
		await provider.DisposeAsync();
		_providers.Remove(provider);
		TranscriptEntry[] entries = [.. sink.Transcripts.SelectMany(static transcript => transcript.Entries)];
		string read = string.Concat(entries.Where(static entry => entry.Direction == TranscriptDirection.Read).Select(static entry => entry.Text));
		string[] fragments = [.. Enumerable.Range(0, PASSWORD.Length - 3).Select(static start => PASSWORD.Substring(start, 4))];

		// Assert
		Assert.False(result.Failed);
		Assert.Contains(entries, static entry => entry.Direction == TranscriptDirection.Write);
		Assert.Equal(1, read.Split("********").Length - 1);
		Assert.EndsWith("show ********\nlab1.example.test>", read, StringComparison.Ordinal);
		Assert.All(entries, entry => Assert.DoesNotContain(fragments, fragment => entry.Text?.Contains(fragment, StringComparison.Ordinal) == true));
	}
}
