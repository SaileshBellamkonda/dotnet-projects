// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the recording transport: that it passes everything through to the transport it wraps and hands the caller the real text, that what it records is masked at record time (also a secret that a read cut in two), that it refuses a recording in which a
/// secret would survive, and that what it writes is the transcript format that the reader reads back; and of the verb that puts it in front of the transport of a credential domain.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The doubles hold nothing to release, and the recorder under test that owns one is disposed by the test that creates it or is the subject of the test.")]
public sealed partial class RecordingTransportTests : IDisposable
{
	private const string SECRET = "hunter2-password";

	private const string REFUSED = "The recording was refused: a secret of the connection would have been written to it.";

	private readonly string _directory = Path.Combine(Path.GetTempPath(), "nettiller-recording-" + Guid.NewGuid().ToString("N"));

	/// <inheritdoc/>
	public void Dispose()
	{
		DisposeProviders();

		if (Directory.Exists(_directory))
		{
			Directory.Delete(_directory, recursive: true);
		}
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static TranscriptEntry Read(double seconds, string text) => new(TimeSpan.FromSeconds(seconds), TranscriptDirection.Read, text);

	private static TranscriptEntry Write(double seconds, string text) => new(TimeSpan.FromSeconds(seconds), TranscriptDirection.Write, text);

	private static TranscriptEntry Close(double seconds) => new(TimeSpan.FromSeconds(seconds), TranscriptDirection.Close, null);

	private static async Task RecordAsync(IDeviceTransport inner, string?[] secrets, MemoryTranscript transcript, ManualTimeProvider time, Func<RecordingTransport, Task> script)
	{
		await using RecordingTransport transport = new(inner, new SecretMasker(secrets), transcript, time);
		await script(transport);
	}

	/// <summary>
	/// Verifies that the constructor refuses a <see langword="null"/> argument with an exception that names it.
	/// </summary>
	/// <param name="argument">The index of the argument that is <see langword="null"/>.</param>
	/// <param name="name">The name of the parameter.</param>
	[Theory]
	[InlineData(0, "inner")]
	[InlineData(1, "masker")]
	[InlineData(2, "transcript")]
	[InlineData(3, "timeProvider")]
	public void Constructor_WithANullArgument_Throws(int argument, string name)
	{
		// Arrange
		IDeviceTransport? inner = argument == 0 ? null : new TransportDouble();
		SecretMasker? masker = argument == 1 ? null : SecretMasker.Empty;
		ISessionTranscript? transcript = argument == 2 ? null : new MemoryTranscript();
		TimeProvider? time = argument == 3 ? null : new ManualTimeProvider();

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => new RecordingTransport(inner!, masker!, transcript!, time!));

		// Assert
		Assert.Equal(name, failure.ParamName);
	}

	/// <summary>
	/// Verifies that an abort reaches the transport that is wrapped, once for each call, when it is asked for the way the session asks (as the abort interface of a transport), and that an abort records nothing.
	/// </summary>
	[Fact]
	public async Task Abort_OnAnAbortableInner_IsForwarded()
	{
		// Arrange
		ProbeTransport inner = new();
		MemoryTranscript transcript = new();
		await using RecordingTransport recorder = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());
		IAbortableTransport transport = Assert.IsAssignableFrom<IAbortableTransport>(recorder);

		// Act
		transport.Abort();
		transport.Abort();
		_ = await recorder.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.Equal(2, inner.Aborts);
		Assert.Empty(transcript.Entries);
	}

	/// <summary>
	/// Verifies that an abort of a transport that cannot be aborted does nothing and does not throw, as the session treats such a transport.
	/// </summary>
	[Fact]
	public async Task Abort_OnAnInnerThatCannotBeAborted_DoesNothing()
	{
		// Arrange
		TransportDouble inner = new();
		await using RecordingTransport recorder = new(inner, SecretMasker.Empty, new MemoryTranscript(), new ManualTimeProvider());
		IAbortableTransport transport = Assert.IsAssignableFrom<IAbortableTransport>(recorder);

		// Act
		Exception? failure = Record.Exception(transport.Abort);

		// Assert
		Assert.Null(failure);
		Assert.Equal(0, inner.Disposals);
	}

	/// <summary>
	/// Verifies that the connection details are the ones the wrapped transport learned.
	/// </summary>
	[Fact]
	public async Task ConnectionDetails_OfAnInnerThatKnowsThem_AreTheOnesOfTheInner()
	{
		// Arrange
		ProbeTransport inner = new() { ConnectionDetails = new DeviceConnectionDetails { ServerVersion = "SSH-2.0-Probe_1.0", HostKeyName = "ssh-ed25519", HostKeyFingerprintSha256 = "SHA256:abc123" } };
		await using RecordingTransport recorder = new(inner, SecretMasker.Empty, new MemoryTranscript(), new ManualTimeProvider());

		// Act
		DeviceConnectionDetails details = Assert.IsAssignableFrom<IDeviceConnectionDetailsSource>(recorder).ConnectionDetails;

		// Assert
		Assert.Equal(new DeviceConnectionDetails { ServerVersion = "SSH-2.0-Probe_1.0", HostKeyName = "ssh-ed25519", HostKeyFingerprintSha256 = "SHA256:abc123" }, details);
	}

	/// <summary>
	/// Verifies that the connection details of a transport that has nothing to tell are empty, which is what the probe reads from a transport that does not offer them.
	/// </summary>
	[Fact]
	public async Task ConnectionDetails_OfAnInnerThatKnowsNone_AreEmpty()
	{
		// Arrange
		await using RecordingTransport recorder = new(new TransportDouble(), SecretMasker.Empty, new MemoryTranscript(), new ManualTimeProvider());

		// Act
		DeviceConnectionDetails details = Assert.IsAssignableFrom<IDeviceConnectionDetailsSource>(recorder).ConnectionDetails;

		// Assert
		Assert.Equal(new DeviceConnectionDetails(), details);
	}

	/// <summary>
	/// Verifies that the transport is alive as long as the wrapped one is.
	/// </summary>
	/// <param name="alive">Whether the wrapped transport is alive.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task IsAlive_FollowsTheInner(bool alive)
	{
		// Arrange
		TransportDouble inner = new() { Alive = alive };
		await using RecordingTransport transport = new(inner, SecretMasker.Empty, new MemoryTranscript(), new ManualTimeProvider());

		// Act
		bool result = transport.IsAlive;

		// Assert
		Assert.Equal(alive, result);
	}

	/// <summary>
	/// Verifies that a read returns the text of the wrapped transport as it is, secret included, and that what is recorded is the same text with the secret masked, stamped with the time of the read.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_ReturnsTheRealTextAndRecordsItMasked()
	{
		// Arrange
		ManualTimeProvider time = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		string text = "Password: " + SECRET + "\r\nrouter#";
		string returned = string.Empty;

		// Act
		await RecordAsync(inner, [SECRET], transcript, time, async transport =>
		{
			time.Advance(TimeSpan.FromSeconds(1.5));
			inner.Enqueue(text);
			returned = transport.ReadAvailable();
			time.Advance(TimeSpan.FromSeconds(1));
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal("Password: hunter2-password\r\nrouter#", returned);
		Assert.Equal([Read(1.5, "Password: ********\r\nrouter#"), Close(2.5)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a read that returns nothing records nothing.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_OfNothing_RecordsNoRead()
	{
		// Arrange
		MemoryTranscript transcript = new();
		string returned = "unset";

		// Act
		await RecordAsync(new TransportDouble(), [SECRET], transcript, new ManualTimeProvider(), async transport =>
		{
			returned = transport.ReadAvailable();
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal(string.Empty, returned);
		Assert.Equal([Close(0)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a masker that holds no secret records the text as it is.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_WithAMaskerOfNoSecret_RecordsTheTextUnchanged()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		inner.Enqueue("show version\r\nrouter#");

		// Act
		await RecordAsync(inner, [], transcript, new ManualTimeProvider(), async transport =>
		{
			_ = transport.ReadAvailable();
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal([Read(0, "show version\r\nrouter#"), Close(0)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a secret that two reads cut in two is recorded masked whole: the first part of the secret is not released with the first read, and the entries are the ones of the reads, the second holding the mask.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_OfASecretCutByAReadBoundary_RecordsNoFragmentOfIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		string[] returned = new string[2];

		// Act
		await RecordAsync(inner, [SECRET], transcript, time, async transport =>
		{
			inner.Enqueue("Password: hunter2-pa");
			returned[0] = transport.ReadAvailable();
			time.Advance(TimeSpan.FromSeconds(2));
			inner.Enqueue("ssword\r\nrouter#");
			returned[1] = transport.ReadAvailable();
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal(["Password: hunter2-pa", "ssword\r\nrouter#"], returned);
		Assert.Equal([Read(0, "Password: "), Read(2, "********\r\nrouter#"), Close(2)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a read that is held back whole, because all of it could still be the beginning of a secret, records nothing for itself: the entry that follows holds the mask, and no empty entry stands between.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_OfAReadThatIsHeldWhole_RecordsNothingForIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();

		// Act
		await RecordAsync(inner, [SECRET], transcript, time, async transport =>
		{
			inner.Enqueue("hunter2-pa");
			_ = transport.ReadAvailable();
			time.Advance(TimeSpan.FromSeconds(1));
			inner.Enqueue("ssword");
			_ = transport.ReadAvailable();
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal([Read(1, "********"), Close(1)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a read is not refused for a short secret that runs on into the held end: the character that follows makes it part of a word, so it is no secret there.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_OfAShortSecretThatRunsIntoTheHeldEnd_IsNotRefused()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();

		// Act
		await RecordAsync(inner, ["cisco", "admin12345"], transcript, new ManualTimeProvider(), async transport =>
		{
			inner.Enqueue("x ciscoa");
			_ = transport.ReadAvailable();
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal([Read(0, "x cisco"), Read(0, "********"), Close(0)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a read is still refused when the mask and the text behind it spell a secret, although more of the read is held.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_OfASecretSpelledByTheMaskInFrontOfTheHeldEnd_IsRefused()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		Exception? refused = null;

		// Act
		await RecordAsync(inner, ["*zz", "longsecret", "q-secret"], transcript, new ManualTimeProvider(), async transport =>
		{
			inner.Enqueue("longsecretzzq");
			refused = Record.Exception(() => transport.ReadAvailable());
			await Task.CompletedTask;
		});

		// Assert
		_ = Assert.IsType<DeviceUnsupportedException>(refused);
	}

	/// <summary>
	/// Verifies that the end of a read that could still have been the beginning of a secret is recorded masked, whole, when the transport is disposed, and not released as it was.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WithAHeldEnding_RecordsItMaskedWhole()
	{
		// Arrange
		ManualTimeProvider time = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();

		// Act
		await RecordAsync(inner, [SECRET], transcript, time, async transport =>
		{
			inner.Enqueue("Password: hunter2-pa");
			_ = transport.ReadAvailable();
			time.Advance(TimeSpan.FromSeconds(3));
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal([Read(0, "Password: "), Read(3, "********"), Close(3)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that the held end of a read is not recorded as the mask when the mask cannot hide it: a secret that is the mask itself is put back by the masking, so the end that could have been its beginning is dropped at the close.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WithAHeldEndingThatTheMaskCannotHide_DropsIt()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();

		// Act
		await RecordAsync(inner, ["********"], transcript, new ManualTimeProvider(), async transport =>
		{
			inner.Enqueue("x ******");
			_ = transport.ReadAvailable();
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal([Read(0, "x "), Close(0)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a write reaches the wrapped transport with the text and the token it was given.
	/// </summary>
	[Fact]
	public async Task WriteAsync_PassesTheTextAndTheTokenToTheInner()
	{
		// Arrange
		using CancellationTokenSource source = new();
		TransportDouble inner = new();
		await using RecordingTransport transport = new(inner, SecretMasker.Empty, new MemoryTranscript(), new ManualTimeProvider());

		// Act
		await transport.WriteAsync("show version\r", source.Token);

		// Assert
		Assert.Equal(["show version\r"], inner.Writes);
		Assert.Equal(source.Token, inner.WriteToken);
	}

	/// <summary>
	/// Verifies that a write with a token that is cancelled is refused by the wrapped transport and leaves nothing in the recording.
	/// </summary>
	[Fact]
	public async Task WriteAsync_WithACancelledToken_ThrowsAndRecordsNothing()
	{
		// Arrange
		using CancellationTokenSource source = new();
		await source.CancelAsync();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		await using RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.WriteAsync("show version\r", source.Token).AsTask());
		_ = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.Empty(inner.Writes);
		Assert.Empty(transcript.Entries);
	}

	/// <summary>
	/// Verifies that a write that was sent is recorded and reported as a success when the token is cancelled while the wrapped transport writes: the text is out, so the cancellation must not report it as unsent.
	/// </summary>
	[Fact]
	public async Task WriteAsync_WhenTheTokenIsCancelledAfterTheWrite_StillRecordsIt()
	{
		// Arrange
		using CancellationTokenSource source = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new() { AfterWrite = source.Cancel };
		await using RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());

		// Act
		await transport.WriteAsync("show version\r", source.Token);

		// Assert
		Assert.True(source.IsCancellationRequested);
		Assert.Equal(["show version\r"], inner.Writes);
		Assert.Equal([Write(0, "show version\r")], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a write that the wrapped transport fails is not recorded, because the text never left.
	/// </summary>
	[Fact]
	public async Task WriteAsync_WhenTheInnerFails_RecordsNothingForIt()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new() { FailWriteWith = new IOException("The channel is closed.") };
		IOException? failure = null;

		// Act
		await RecordAsync(inner, [], transcript, new ManualTimeProvider(), async transport =>
		{
			failure = await Assert.ThrowsAsync<IOException>(() => transport.WriteAsync("show version\r", Ct).AsTask());
		});

		// Assert
		Assert.Equal("The channel is closed.", failure!.Message);
		Assert.Equal([Close(0)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a write of <see langword="null"/> is refused with an exception that names the parameter, and that nothing reaches the wrapped transport.
	/// </summary>
	[Fact]
	public async Task WriteAsync_WithNullData_Throws()
	{
		// Arrange
		TransportDouble inner = new();
		await using RecordingTransport transport = new(inner, SecretMasker.Empty, new MemoryTranscript(), new ManualTimeProvider());

		// Act
		ArgumentNullException failure = await Assert.ThrowsAsync<ArgumentNullException>(() => transport.WriteAsync(null!, Ct).AsTask());

		// Assert
		Assert.Equal("data", failure.ParamName);
		Assert.Empty(inner.Writes);
	}

	/// <summary>
	/// Verifies that the timeout and the token of a wait reach the wrapped transport as they were given.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_PassesTheTimeoutAndTheTokenToTheInner()
	{
		// Arrange
		using CancellationTokenSource source = new();
		TransportDouble inner = new();
		await using RecordingTransport transport = new(inner, SecretMasker.Empty, new MemoryTranscript(), new ManualTimeProvider());

		// Act
		_ = await transport.WaitForDataAsync(TimeSpan.FromSeconds(7), source.Token);

		// Assert
		Assert.Equal((TimeSpan.FromSeconds(7), source.Token, 1), (inner.WaitTimeout, inner.WaitToken, inner.WaitCalls));
	}

	/// <summary>
	/// Verifies that a wait with a token that is cancelled ends before the wrapped transport is asked: what is queued is written first, and the cancellation is observed by that.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WithACancelledToken_ThrowsBeforeAskingTheInner()
	{
		// Arrange
		using CancellationTokenSource source = new();
		await source.CancelAsync();
		TransportDouble inner = new();
		await using RecordingTransport transport = new(inner, SecretMasker.Empty, new MemoryTranscript(), new ManualTimeProvider());

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.WaitForDataAsync(TimeSpan.FromSeconds(1), source.Token).AsTask());

		// Assert
		Assert.Equal(0, inner.WaitCalls);
	}

	/// <summary>
	/// Verifies that an entry that the transcript failed to take once is kept and written by the next flush, not lost with the failure.
	/// </summary>
	[Fact]
	public async Task Entries_AfterATransientAppendFailure_AreWrittenByTheNextFlush()
	{
		// Arrange
		MemoryTranscript transcript = new() { FailNextAppendWith = new IOException("The store is busy.") };
		TransportDouble inner = new();
		await using RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());

		// Act
		IOException failure = await Assert.ThrowsAsync<IOException>(() => transport.WriteAsync("show version\r", Ct).AsTask());
		_ = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.Equal("The store is busy.", failure.Message);
		Assert.Equal([Write(0, "show version\r")], transcript.Entries);
	}

	/// <summary>
	/// Verifies that the transcript is disposed before the wrapped transport, so a transport that is slow or fails to close cannot cost the recording.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_DisposesTheTranscriptBeforeTheInner()
	{
		// Arrange
		List<string> events = [];
		MemoryTranscript transcript = new() { Events = events };
		TransportDouble inner = new() { Events = events };
		RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());

		// Act
		await transport.DisposeAsync();

		// Assert
		Assert.Equal(["transcript", "inner"], events);
	}

	/// <summary>
	/// Verifies that a write is forwarded as it is and recorded masked, so a password typed at a login dialog never reaches the recording.
	/// </summary>
	[Fact]
	public async Task WriteAsync_OfATypedSecret_ForwardsTheTextAndRecordsItMasked()
	{
		// Arrange
		ManualTimeProvider time = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();

		// Act
		await RecordAsync(inner, [SECRET], transcript, time, async transport =>
		{
			time.Advance(TimeSpan.FromSeconds(0.5));
			await transport.WriteAsync("show version\r", Ct);
			time.Advance(TimeSpan.FromSeconds(0.5));
			await transport.WriteAsync(SECRET + "\r", Ct);
		});

		// Assert
		Assert.Equal(["show version\r", "hunter2-password\r"], inner.Writes);
		Assert.Equal([Write(0.5, "show version\r"), Write(1, "********\r"), Close(1)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that entries reach the transcript while the transport is in use, not only when it is disposed: a write is in the transcript when the call returns, and a read is in it once the transport has been waited on.
	/// </summary>
	[Fact]
	public async Task Entries_ReachTheTranscriptBeforeTheTransportIsDisposed()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		await using RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());

		// Act
		await transport.WriteAsync("show version\r", Ct);
		int afterWrite = transcript.Entries.Count;
		inner.Enqueue("router#");
		_ = transport.ReadAvailable();
		_ = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.Equal(1, afterWrite);
		Assert.Equal([Write(0, "show version\r"), Read(0, "router#")], transcript.Entries);
	}

	/// <summary>
	/// Verifies that waiting for data is forwarded and answered by the wrapped transport.
	/// </summary>
	/// <param name="queued">Whether the wrapped transport has text to read.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task WaitForDataAsync_IsAnsweredByTheInner(bool queued)
	{
		// Arrange
		TransportDouble inner = new();
		if (queued)
		{
			inner.Enqueue("router#");
		}

		await using RecordingTransport transport = new(inner, SecretMasker.Empty, new MemoryTranscript(), new ManualTimeProvider());

		// Act
		bool available = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.Equal(queued, available);
	}

	/// <summary>
	/// Verifies that disposing records the close, disposes the transcript and the wrapped transport, and that a second disposal changes nothing.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_RecordsTheCloseOnceAndDisposesBothSides()
	{
		// Arrange
		ManualTimeProvider time = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, time);
		time.Advance(TimeSpan.FromSeconds(4));

		// Act
		await transport.DisposeAsync();
		await transport.DisposeAsync();

		// Assert
		Assert.Equal([Close(4)], transcript.Entries);
		Assert.True(transcript.Disposed);
		Assert.Equal(1, inner.Disposals);
	}

	/// <summary>
	/// Verifies that a transcript that cannot be disposed does not keep the wrapped transport open either: it is disposed, and the failure reaches the caller.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheTranscriptCannotBeDisposed_StillDisposesTheInner()
	{
		// Arrange
		MemoryTranscript transcript = new() { FailDisposeWith = new IOException("The store would not close.") };
		TransportDouble inner = new();
		RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());

		// Act
		IOException failure = await Assert.ThrowsAsync<IOException>(() => transport.DisposeAsync().AsTask());

		// Assert
		Assert.Equal("The store would not close.", failure.Message);
		Assert.Equal(1, inner.Disposals);
	}

	/// <summary>
	/// Verifies that a transcript that fails does not keep the wrapped transport open: it is disposed, the transcript is disposed, and the failure reaches the caller.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheTranscriptFails_StillDisposesTheInner()
	{
		// Arrange
		MemoryTranscript transcript = new() { FailAppendWith = new IOException("The store is gone.") };
		TransportDouble inner = new();
		RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());

		// Act
		IOException failure = await Assert.ThrowsAsync<IOException>(() => transport.DisposeAsync().AsTask());

		// Assert
		Assert.Equal("The store is gone.", failure.Message);
		Assert.True(transcript.Disposed);
		Assert.Equal(1, inner.Disposals);
	}

	/// <summary>
	/// Verifies that a text in which a secret would survive masking is refused on a read, with a fixed message that does not quote the secret, that nothing of it is recorded, and that the caller gets no text: a secret that is the mask itself,
	/// or a short run of the mask character, is put back by the masking and cannot be hidden.
	/// </summary>
	/// <param name="secret">The secret.</param>
	[Theory]
	[InlineData("********")]
	[InlineData("***")]
	[InlineData("*****")]
	public async Task ReadAvailable_WhenASecretWouldSurvive_RefusesWithAFixedMessage(string secret)
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		string text = "login: " + secret + " ok\r\n";
		DeviceUnsupportedException? failure = null;

		// Act
		await RecordAsync(inner, [secret], transcript, new ManualTimeProvider(), async transport =>
		{
			inner.Enqueue(text);
			failure = Assert.Throws<DeviceUnsupportedException>(transport.ReadAvailable);
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal(REFUSED, failure!.Message);
		Assert.DoesNotContain(secret, failure.Message, StringComparison.Ordinal);
		Assert.Equal([Close(0)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a write in which a secret would survive masking is refused before anything is sent, with the same fixed message.
	/// </summary>
	[Fact]
	public async Task WriteAsync_WhenASecretWouldSurvive_RefusesBeforeSending()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		DeviceUnsupportedException? failure = null;

		// Act
		await RecordAsync(inner, ["********"], transcript, new ManualTimeProvider(), async transport =>
		{
			failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => transport.WriteAsync("pass ******** end\r", Ct).AsTask());
		});

		// Assert
		Assert.Equal(REFUSED, failure!.Message);
		Assert.Empty(inner.Writes);
		Assert.Equal([Close(0)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that what the transport writes through the file transcript sink is a transcript the reader reads back, entry for entry, with the header of the session, and that no byte of the file holds a configured secret.
	/// </summary>
	[Fact]
	public async Task Output_OfARecording_RoundTripsThroughTheReaderAndHoldsNoSecret()
	{
		// Arrange
		Guid id = Guid.Parse("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0");
		ManualTimeProvider time = new();
		FileSessionTranscriptSink sink = new(new SessionTranscriptFileOptions { Directory = _directory }, time);
		ISessionTranscript transcript = await sink.OpenAsync(new TranscriptSessionInfo { SessionId = id, DeviceType = "generic" }, Ct);
		TransportDouble inner = new();

		// Act
		await using (RecordingTransport transport = new(inner, new SecretMasker([SECRET]), transcript, time))
		{
			time.Advance(TimeSpan.FromMilliseconds(250));
			await transport.WriteAsync(SECRET + "\r", Ct);
			time.Advance(TimeSpan.FromMilliseconds(750));
			inner.Enqueue("Welcome " + SECRET + "\r\nrouter#");
			_ = transport.ReadAvailable();
			time.Advance(TimeSpan.FromMilliseconds(1000));
		}

		SessionRecording recording = await TranscriptReader.ReadSessionAsync(_directory, id, Ct);
		string raw = string.Concat(Directory.GetFiles(_directory, "*.ndjson").Select(File.ReadAllText));

		// Assert
		Assert.Equal(new TranscriptSessionInfo { SessionId = id, DeviceType = "generic", Kind = TranscriptKind.Cli }, recording.Session);
		Assert.Equal(
			[
				new TranscriptEntry(TimeSpan.FromMilliseconds(250), TranscriptDirection.Write, "********\r"),
				new TranscriptEntry(TimeSpan.FromMilliseconds(1000), TranscriptDirection.Read, "Welcome ********\r\nrouter#"),
				new TranscriptEntry(TimeSpan.FromMilliseconds(2000), TranscriptDirection.Close, null),
			],
			recording.Entries);
		Assert.False(recording.IsTruncated);
		Assert.DoesNotContain(SECRET, raw, StringComparison.Ordinal);
	}
}
