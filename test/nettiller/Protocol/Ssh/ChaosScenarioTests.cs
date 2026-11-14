// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// One chaos scenario for each race of the SSH carrier rules (<c>docs/dev/nettiller/design-rules.md</c> section 17.2), on a real SSH connection over loopback to the scripted server of the test kit: a chosen interleaving between the client, the connection and a server that closes, floods or
/// stays silent at a chosen instant. A scenario fixes the instants it can fix (a reader that is held behind the stream, a server that closes with no delay, a gate that releases every opener at once) and sweeps the ones it cannot (the distance between the close of the client and the
/// close of the server), and asserts the outcome that must hold at every instant: all the text arrived, every connection ended, no thread and no abandoned close was left, a channel was admitted exactly when the budget had room. The server runs in real time, so every wait is bounded
/// and no scenario asserts that anything was quick.
/// </summary>
/// <remarks>
/// The rows of section 17.2 that no scenario here covers, and why, are in the summaries of the tests that stand beside them: the probes of a server need a server that sends them, and the order of authentication needs a server that offers more than a password.
/// </remarks>
[Collection(SshExclusiveCollection.NAME)]
public sealed partial class ChaosScenarioTests
{
	// The longest a scenario may take before it is failed instead of hung: a regression of a close or of a wait does not end by itself.
	private const int HANG_GUARD = 180_000;

	private const string THREAD_PREFIX = "nt-ssh-";

	private const string EXIT = "exit";

	private const string DUMP = "dump";

	// Text of the server's choosing that no exception of the client may repeat.
	private const string MARKER = "device-text-marker-9c1e";

	private static readonly TimeSpan _boundForAClose = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _idleBound = TimeSpan.FromSeconds(15);

	// A device that answers the line "exit" with a farewell and closes the channel, and the line "dump" with the given text, then closes the channel as well.
	private static RawDevices.Answer? ExitOrDump(string line, string dump) =>
		line switch
		{
			EXIT => new RawDevices.Answer("logout\r\n", Close: true),
			DUMP => new RawDevices.Answer(dump, Close: true),
			_ => null,
		};

	// A text of numbered rows, so that a row that is lost, repeated or moved shows in a comparison.
	private static string Rows(int count, string tail = "") =>
		string.Concat(Enumerable.Range(0, count).Select(row => string.Create(CultureInfo.InvariantCulture, $"row {row:D6} of the dump{tail}\r\n")));

	private static void SpinFor(int microseconds)
	{
		long ticks = microseconds * Stopwatch.Frequency / 1_000_000;
		long start = Stopwatch.GetTimestamp();
		while (Stopwatch.GetTimestamp() - start < ticks)
		{
			Thread.SpinWait(20);
		}
	}
}
