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
}
