// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of session creation, disposal, and the fake session factory.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DeviceSessionLifecycleTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies the documented defaults and that credentials never appear in the text form.
	/// </summary>
	[Fact]
	public void DeviceConnectionOptions_Defaults_MatchTheDocumentedValuesAndRedactToString()
	{
		// Arrange
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "cisco_ios",
			Transport = TransportDescriptor.ForSshLike(),
			Password = "hunter2",
			PrivilegedModeSecret = "enable-secret",
		};

		// Act
		string text = options.ToString();

		// Assert
		Assert.Equal(22, options.Port);
		Assert.Equal(TimeSpan.FromSeconds(30), options.ConnectionTimeout);
		Assert.Equal(TimeSpan.FromSeconds(10), options.ReadTimeout);
		Assert.Equal(TimeSpan.FromSeconds(15), options.ConfigReadTimeout);
		Assert.Same(TimeProvider.System, options.TimeProvider);
		Assert.Equal(Encoding.UTF8, options.Encoding);
		Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
		Assert.DoesNotContain("enable-secret", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an unknown device type fails with an unsupported error and releases the transport.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithUnknownDeviceType_ThrowsAndDisposesTheTransport()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("no_such_platform", transport, time);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.True(transport.Disposed);
		Assert.Empty(transport.Writes);
	}

	#region Creation

	/// <summary>
	/// Verifies that a failed session preparation releases the transport without a logout: the state of the shell is unknown after the failure, so the driver
	/// cleanup (which would wait for a prompt) is skipped.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WhenPreparationFails_DisposesTheTransportWithoutALogout()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time);
		transport.Responder = _ => [];

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.True(transport.Disposed);
		Assert.DoesNotContain("exit\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that the session reports the device type it was opened with, the Enter key of its platform, whether it is alive, the terminal setting of its platform, and what the transport learned about the device while it connected.
	/// </summary>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session takes ownership of the transport and disposes it.")]
	public async Task CreateAsync_ExposesConnectionDetails()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		DeviceConnectionDetails details = new() { ServerVersion = "SSH-2.0-scripted", HostKeyName = "ssh-ed25519", HostKeyFingerprintSha256 = "fingerprint" };
		DetailedDisposalReportingTransport transport = new(device.Attach(_time), null, details);

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, TestSessions.Options("cisco_ios", _time), Ct);

		// Assert
		Assert.Equal("cisco_ios", session.DeviceType);
		Assert.Equal("\n", session.Driver.Platform.Terminal.EnterSequence);
		Assert.True(session.IsAlive);
		Assert.False(session.StripEscapeSequences);
		Assert.Same(details, session.ConnectionDetails);
	}

	/// <summary>
	/// Verifies that the Enter key sequence can be overridden per connection.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithEnterSequence_UsesItForEveryEnter()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = TestSessions.Options("cisco_ios", _time, enterSequence: "\r");

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Assert
		Assert.Equal("\r", transport.Writes[0]);
		Assert.Equal("terminal width 511\r", transport.Writes[1]);
	}

	#endregion

	#region Disposal

	/// <summary>
	/// Verifies that disposing twice is harmless and the session then rejects use.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_IsIdempotentAndBlocksFurtherUse()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		await session.DisposeAsync();
		int writesAfterFirst = transport.Writes.Count;
		await session.DisposeAsync();

		// Assert
		Assert.Equal(writesAfterFirst, transport.Writes.Count);
		Assert.False(session.IsAlive);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => session.SendCommandAsync("show clock", null, Ct));
		await Assert.ThrowsAsync<ObjectDisposedException>(() => session.ReadAsync(Ct));
	}

	/// <summary>
	/// Verifies that a channel the device already closed is not written to during disposal.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheChannelIsClosed_SkipsCleanupAndReleasesTheTransport()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		int writes = transport.Writes.Count;
		transport.Close();

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(writes, transport.Writes.Count);
		Assert.True(transport.Disposed);
		Assert.False(session.IsAlive);
	}

	/// <summary>
	/// Verifies that a device that stops answering after the open cannot make disposal throw: the prompt the open ended at still shows the privileged mode, so the close writes the logout
	/// without waiting for the device, and the transport is closed.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheDeviceStopsAnswering_DoesNotThrowAndStillLogsOut()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		transport.Responder = _ => [];

		// Act
		Exception? failure = await Record.ExceptionAsync(async () => await session.DisposeAsync());

		// Assert
		Assert.Null(failure);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the transport state is reflected by <see cref="DeviceSession.IsAlive"/>.
	/// </summary>
	[Fact]
	public async Task IsAlive_WhenTheDeviceDisconnects_BecomesFalse()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		transport.Close();

		// Assert
		Assert.False(session.IsAlive);
	}

	#endregion

	#region Options and fake factory

	/// <summary>
	/// Verifies that the fake factory opens real prepared sessions and records the requested options.
	/// </summary>
	[Fact]
	public async Task FakeDeviceSessionFactory_ConnectAsync_OpensPreparedSessionsAndRecordsOptions()
	{
		// Arrange
		FakeDeviceSessionFactory factory = new(_ => new CiscoIosScript("router", startPrivileged: true).Attach(_time));
		DeviceConnectionOptions options = TestSessions.Options("cisco_ios", _time);

		// Act
		await using DeviceSession session = await factory.ConnectAsync(options, Ct);

		// Assert
		Assert.Equal("router", session.BasePrompt);
		Assert.Same(options, Assert.Single(factory.Connections));
		Assert.Single(factory.Transports);
	}

	/// <summary>
	/// Verifies that an injected failure surfaces from the next connection only.
	/// </summary>
	[Fact]
	public async Task FakeDeviceSessionFactory_FailNextConnect_FailsOnlyOnce()
	{
		// Arrange
		FakeDeviceSessionFactory factory = new(_ => new CiscoIosScript("router", startPrivileged: true).Attach(_time));
		factory.FailNextConnect(new DeviceConnectTimeoutException("no route to host"));
		DeviceConnectionOptions options = TestSessions.Options("cisco_ios", _time);

		// Act
		Task<DeviceSession> failing = factory.ConnectAsync(options, Ct);
		await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => failing);
		await using DeviceSession session = await factory.ConnectAsync(options, Ct);

		// Assert
		Assert.Equal(2, factory.Connections.Count);
		Assert.True(session.IsAlive);
	}

	#endregion

	#region Session log

	/// <summary>
	/// Verifies that the password and the enable secret never reach the session log.
	/// </summary>
	[Fact]
	public async Task TranscriptWriter_MasksThePasswordAndSecret()
	{
		// Arrange
		using StringWriter log = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		transport.On("\n", string.Empty);
		DeviceConnectionOptions options = TestSessions.Options("generic", _time, transcriptWriter: log);
		DeviceSession session = await TestSessions.OpenAsync(transport, options);
		transport.Emit($"echo {TestSessions.PASSWORD} and {TestSessions.SECRET} done");

		// Act
		await session.ReadAsync(Ct);
		await session.DisposeAsync();

		// Assert
		Assert.Equal("echo ******** and ******** done", log.ToString());
	}

	/// <summary>
	/// Verifies that a secret split across two reads is masked too (no fragment is written).
	/// </summary>
	[Fact]
	public async Task TranscriptWriter_WithSecretSplitAcrossReads_MasksTheWholeSecret()
	{
		// Arrange
		using StringWriter log = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		transport.On("\n", string.Empty);
		DeviceConnectionOptions options = TestSessions.Options("generic", _time, transcriptWriter: log);
		DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		transport.Emit("abc login-p4");
		await session.ReadAsync(Ct);
		string afterFirstRead = log.ToString();
		transport.Emit("ssword xyz");
		await session.ReadAsync(Ct);
		await session.DisposeAsync();

		// Assert
		Assert.Equal("abc ", afterFirstRead);
		Assert.Equal("abc ******** xyz", log.ToString());
	}

	/// <summary>
	/// Verifies that a held-back secret prefix is masked when the session closes.
	/// </summary>
	[Fact]
	public async Task TranscriptWriter_WithIncompleteSecretAtClose_MasksTheHeldBackFragment()
	{
		// Arrange
		using StringWriter log = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		transport.On("\n", string.Empty);
		DeviceConnectionOptions options = TestSessions.Options("generic", _time, transcriptWriter: log);
		DeviceSession session = await TestSessions.OpenAsync(transport, options);
		transport.Emit("value s3c");

		// Act
		await session.ReadAsync(Ct);
		await session.DisposeAsync();

		// Assert
		Assert.Equal("value ********", log.ToString());
	}

	/// <summary>
	/// Verifies that writes are recorded (and masked) only when requested.
	/// </summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TranscriptWriter_RecordWritesOption_ControlsWhetherWritesAreLogged(bool recordWrites)
	{
		// Arrange
		using StringWriter log = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		transport.On("\n", string.Empty);
		DeviceConnectionOptions options = TestSessions.Options("generic", _time, transcriptWriter: log, transcriptRecordsWrites: recordWrites);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		await session.WriteAsync("show clock\n", Ct);
		await session.WriteSecretAsync(Ct);

		// Assert
		string text = log.ToString();
		Assert.Equal(recordWrites, text.Contains("show clock", StringComparison.Ordinal));
		Assert.Equal(recordWrites, text.Contains("********\n", StringComparison.Ordinal));
		Assert.DoesNotContain(TestSessions.SECRET, text, StringComparison.Ordinal);
		Assert.Equal("s3cret\n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that the final logout command is always recorded, while other writes are not.
	/// </summary>
	[Fact]
	public async Task TranscriptWriter_RecordsTheFinalLogoutEvenWhenWritesAreNotRecorded()
	{
		// Arrange
		using StringWriter log = new();
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = TestSessions.Options("cisco_ios", _time, transcriptWriter: log);
		DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		await session.DisposeAsync();

		// Assert
		string text = log.ToString();
		Assert.EndsWith("exit\n", text, StringComparison.Ordinal);
		Assert.Equal(1, CountOccurrences(text, "terminal width 511"));
	}

	/// <summary>
	/// Verifies that the session disposes the session log writer only when told to.
	/// </summary>
	[Theory]
	[InlineData(false, false)]
	[InlineData(true, true)]
	public async Task TranscriptWriter_DisposeOption_ControlsWhetherTheWriterIsDisposed(bool disposeWriter, bool expectedDisposed)
	{
		// Arrange
		TrackingWriter log = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, string.Empty);
		transport.On("\n", string.Empty);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "generic",
			Transport = TransportDescriptor.ForSshLike(),
			TimeProvider = _time,
			TranscriptWriter = log,
			DisposeTranscriptWriter = disposeWriter,
		};
		DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(expectedDisposed, log.WasDisposed);
		if (!expectedDisposed)
		{
			await log.DisposeAsync();
		}
	}

	private static int CountOccurrences(string text, string value)
	{
		int count = 0;
		int index = 0;
		while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
		{
			count++;
			index += value.Length;
		}

		return count;
	}

	private sealed class TrackingWriter : StringWriter
	{
		public bool WasDisposed { get; private set; }

		protected override void Dispose(bool disposing)
		{
			WasDisposed = true;
			base.Dispose(disposing);
		}
	}

	#endregion
}
