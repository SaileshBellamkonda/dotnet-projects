// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the replay transport: what it replays from a recording in each mode, when the reads of a recording become readable on the manual clock, the six-hour fuse, the channel it presents to a session, the checks that a recording passes when it is loaded, the diff that a mismatch
/// carries, and, in the other parts of this class, the protocol that serves it to a session.
/// </summary>
/// <remarks>
/// A test builds a recording from literal entries (a read or a write at a millisecond offset), opens a transport over it on a manual clock, writes what a session would write and reads and waits as a session does. Every expected text, message and time is a literal: the tests do not read
/// the constants of the transport.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The test disposes every transport it opens when it ends; the transports that a test builds only to refuse them are never created.")]
public sealed partial class ReplayTransportTests : IAsyncDisposable
{
	private readonly ManualTimeProvider _time = new();

	private readonly List<ReplayTransport> _transports = [];

	private readonly string _directory = Path.Combine(Path.GetTempPath(), "nettiller-replay-" + Guid.NewGuid().ToString("N"));

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		foreach (ReplayTransport transport in _transports)
		{
			await transport.DisposeAsync();
		}

		await DisposeProvidersAsync();

		if (Directory.Exists(_directory))
		{
			Directory.Delete(_directory, recursive: true);
		}
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static TranscriptEntry R(int milliseconds, string text) => new(TimeSpan.FromMilliseconds(milliseconds), TranscriptDirection.Read, text);

	private static TranscriptEntry W(int milliseconds, string text) => new(TimeSpan.FromMilliseconds(milliseconds), TranscriptDirection.Write, text);

	private static TranscriptEntry Closed(int milliseconds) => new(TimeSpan.FromMilliseconds(milliseconds), TranscriptDirection.Close, null);

	private static TranscriptEntry Failed(int milliseconds) => new(TimeSpan.FromMilliseconds(milliseconds), TranscriptDirection.Error, "The session failed.");

	private static SessionRecording Recording(IReadOnlyList<TranscriptEntry> entries, TranscriptKind kind = TranscriptKind.Cli, bool truncated = false) => new()
	{
		Session = new TranscriptSessionInfo { SessionId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e"), DeviceType = "generic", Kind = kind },
		Entries = entries,
		IsTruncated = truncated,
	};

	private static SecretMasker Masking(params IEnumerable<string> secrets) => new(secrets);

	/// <summary>Asserts that an exception carries none of the texts anywhere a caller could read it: not in its message, not in its text form (which holds the inner exceptions), not in an inner exception, and not in the entries of its data.</summary>
	private static void AssertCarriesNoneOf(Exception exception, params IEnumerable<string> texts)
	{
		Assert.Null(exception.InnerException);
		string everything = exception.ToString();
		foreach (DictionaryEntry entry in exception.Data)
		{
			everything += "|" + entry.Key + "|" + entry.Value;
		}

		foreach (string text in texts)
		{
			Assert.DoesNotContain(text, exception.Message, StringComparison.Ordinal);
			Assert.DoesNotContain(text, everything, StringComparison.Ordinal);
		}
	}

	private ReplayTransport Open(ReplayMode mode, IReadOnlyList<TranscriptEntry> entries, SecretMasker? masker = null, int? limit = null)
	{
		ReplayTransport transport = limit is { } max
			? new ReplayTransport(Recording(entries), mode, _time, masker ?? SecretMasker.Empty, max)
			: new ReplayTransport(Recording(entries), mode, _time, masker ?? SecretMasker.Empty);
		_transports.Add(transport);
		return transport;
	}

	/// <summary>Writes a text, waits for what it is answered with (a second at most) and reads it.</summary>
	private static async Task<string> SayAsync(ReplayTransport transport, string text)
	{
		await transport.WriteAsync(text, Ct);
		_ = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		return transport.ReadAvailable();
	}

	/// <summary>Writes a text that the recording does not expect and returns the mismatch.</summary>
	private static async Task<ReplayMismatchException> MismatchOfAsync(ReplayTransport transport, string text) =>
		await Assert.ThrowsAsync<ReplayMismatchException>(async () => await transport.WriteAsync(text, Ct));
}
