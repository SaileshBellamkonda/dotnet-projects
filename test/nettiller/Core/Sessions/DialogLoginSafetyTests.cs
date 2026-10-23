// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of the login dialog's hard safety rules (<see cref="DeviceDriver.DialogLoginAsync"/> and its
/// <see cref="TerminalServerDriver"/> override) and of session-log secret masking
/// over a login dialog, against <see cref="ScriptedDeviceTransport"/> and <see cref="ManualTimeProvider"/> (no socket).
/// </summary>
/// <remarks>
/// A device type that needs Telnet is refused before a connection is attempted by <see cref="Transport.DeviceConnectionBuilder"/>,
/// <see cref="NetTillerClient"/> and <see cref="Transport.DeviceSessionFactory"/> (see <c>NetTillerTelnetRejectionTests</c> and
/// <c>DeviceConnectionBuilderTelnetTests</c>); this class tests the login exchange itself by calling
/// <see cref="DeviceSession.CreateAsync"/> directly with a <c>_telnet</c> device type, which is how a caller that already holds an
/// open transport (the real <see cref="Transport.DeviceSessionFactory"/>, once its own <c>AllowTelnet</c> gate has passed) reaches it.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DialogLoginSafetyTests
{
	private const string CISCO_IOS = "cisco_ios";

	private const string GENERIC = "generic";

	private static readonly TransportDescriptor _telnet = TransportDescriptor.ForTelnetLike();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	#region Session-log masking over Telnet

	/// <summary>
	/// Verifies that the login password is masked in the session log during a Telnet login exchange, that the enable secret
	/// (never sent during login) does not appear either, and that ordinary, non-secret banner and prompt text is left alone: masking
	/// works on the session's read/write path regardless of which transport produced the text.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_PasswordIsMaskedInTheTranscript_ButOrdinaryTextIsNot()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "lab-1#");
		transport.Emit("\r\nUsername: ");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal))
			{
				loggedIn = true;

				// Writes are not recorded in the session log by default (the option that records them is off), so the only way this password value can reach the log at all is
				// echoed back in a read, the way some devices do; that is what this checks the masking against.
				return [new ScriptChunk("\r\n" + TestSessions.PASSWORD + "\r\nlab-1#")];
			}

			if (!loggedIn && write.TrimEnd('\r', '\n').Equals("netops", StringComparison.Ordinal))
			{
				return [new ScriptChunk("Password: ")];
			}

			return loggedIn ? null : [];
		};
		using StringWriter transcriptWriter = new();
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet, transcriptWriter: transcriptWriter);

		// Act
		await using (DeviceSession session = await TestSessions.OpenAsync(transport, options))
		{
			Assert.True(session.IsAlive);
		}

		// Assert
		string log = transcriptWriter.ToString();
		Assert.DoesNotContain(TestSessions.PASSWORD, log, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.SECRET, log, StringComparison.Ordinal);
		Assert.Contains("********", log, StringComparison.Ordinal);
		Assert.Contains("Username: ", log, StringComparison.Ordinal);
		Assert.Contains("lab-1#", log, StringComparison.Ordinal);
	}

	#endregion

	#region Hard safety rule: the password is sent at most once

	/// <summary>
	/// Verifies that when the device's login prompt asks for the password a second time (simulating a rejected
	/// credential), the login fails with <see cref="DeviceAuthenticationException"/> instead of sending the password again.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_PasswordPromptReappearsAfterItWasSent_ThrowsWithoutResending()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		transport.Emit("Username: ");
		transport.Responder = write =>
		{
			if (write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal))
			{
				// The device rejects the password and asks again, instead of showing a prompt.
				return [new ScriptChunk("Password: ")];
			}

			if (write.TrimEnd('\r', '\n').Equals("netops", StringComparison.Ordinal))
			{
				return [new ScriptChunk("Password: ")];
			}

			return [];
		};
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Contains("asked for the credentials again", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Equal(1, transport.Writes.Count(w => w.Contains(TestSessions.PASSWORD, StringComparison.Ordinal)));
	}

	#endregion

	#region EOF and "no credentials configured"

	/// <summary>
	/// Verifies that a write failing during login (a plain socket library never raises this from a write, but the real
	/// <see cref="Transport.TelnetTransport"/> does, as <see cref="DeviceConnectionException"/>) is also reported as
	/// <see cref="DeviceAuthenticationException"/>, and specifically that the broadened catch added for this does not also
	/// swallow a <see cref="DeviceAuthenticationException"/> already thrown from inside the same login loop (it derives from
	/// <see cref="DeviceConnectionException"/>, so a catch that is not careful about the distinction would re-wrap it here too).
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_WriteFailsPartwayThroughLogin_ThrowsDeviceAuthenticationException()
	{
		// Arrange: the device already has a user name prompt on the channel (no write needed to see it, since login now
		// reads first), but the reply to it -- the first write of the exchange -- fails at the transport layer, the way
		// the real Telnet transport reports a broken connection.
		ManualTimeProvider time = new();
		ScriptedDeviceTransport inner = TestSessions.NewTransport(time);
		inner.Emit("Username: ");
		await using WriteFailsAfterTransport transport = new(inner, failAfterWrites: 1);
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Equal("Dialog login failed: the device closed the connection before login completed.", failure.Message);
		Assert.IsType<DeviceConnectionException>(failure.InnerException);
	}

	/// <summary>Verifies that a device reporting no password is configured fails login immediately, without echoing the device's message.</summary>
	[Fact]
	public async Task DialogLoginAsync_DeviceReportsNoPasswordConfigured_ThrowsDeviceAuthenticationException()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		transport.Emit("Password required, but none set\r\n");
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Contains("no password is configured", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Password required, but none set", failure.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Overall connection timeout

	/// <summary>
	/// Verifies that a login that never reaches a prompt fails with <see cref="DeviceAuthenticationException"/> once
	/// <see cref="DeviceConnectionOptions.ConnectionTimeout"/> elapses, not with a raw <see cref="OperationCanceledException"/>.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_NeverReachesAPrompt_FailsAtTheConnectionTimeout()
	{
		// Arrange: no rule or Responder is registered, so a write would normally fall back to the transport's default
		// echo-and-prompt behaviour, which always contains a prompt and would let login succeed at once; the empty
		// Responder keeps the channel genuinely silent so the connection timeout is what ends the login.
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		transport.Responder = _ => [];
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = CISCO_IOS,
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = time,
			ConnectionTimeout = TimeSpan.FromSeconds(5),
			ReadTimeout = TimeSpan.FromSeconds(1),
			Transport = TransportDescriptor.ForTelnetLike(),
		};

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Contains("did not complete within the connection timeout", failure.Message, StringComparison.Ordinal);
		Assert.True(time.Elapsed >= TimeSpan.FromSeconds(5));
	}

	#endregion

	#region Username is optional

	/// <summary>Verifies that a session with no configured user name completes login on a password-only prompt, and never writes a user name.</summary>
	[Fact]
	public async Task DialogLoginAsync_NoUsernameConfigured_SucceedsOnAPasswordOnlyPrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "lab-1#");
		transport.Emit("Password: ");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal))
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nlab-1#")];
			}

			return loggedIn ? null : [];
		};
		DeviceConnectionOptions options = TestSessions.Options(CISCO_IOS, time, protocol: _telnet, username: null);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Assert
		Assert.True(session.IsAlive);
		Assert.DoesNotContain(transport.Writes, w => w.TrimEnd('\r', '\n').Equals("netops", StringComparison.Ordinal));
	}

	#endregion

	#region Vendor variants

	/// <summary>Verifies the terminal-server override: it writes nothing at all during login.</summary>
	[Fact]
	public async Task TerminalServerDriver_DialogLoginAsync_WritesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time);
		DeviceConnectionOptions options = TestSessions.Options(GENERIC, time, protocol: _telnet);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Assert
		Assert.True(session.IsAlive);
		Assert.Equal(string.Empty, session.BasePrompt);
		string write = Assert.Single(transport.Writes);
		Assert.Equal("\n", write);
	}

	#endregion

	/// <summary>
	/// Wraps a <see cref="ScriptedDeviceTransport"/> so that a write starting from the given 1-based count throws
	/// <see cref="DeviceConnectionException"/>, matching the real <see cref="Transport.TelnetTransport"/>'s contract for a
	/// write against a broken connection (the scripted double itself throws a raw <see cref="IOException"/> only after
	/// <see cref="ScriptedDeviceTransport.Close"/>, which no real transport does to a caller; see the test above).
	/// </summary>
	/// <param name="inner">The wrapped transport.</param>
	/// <param name="failAfterWrites">The 1-based write count at which, and after which, <see cref="WriteAsync"/> fails.</param>
	private sealed class WriteFailsAfterTransport(ScriptedDeviceTransport inner, int failAfterWrites) : IDeviceTransport
	{
		private int _writeCount;

		public bool IsAlive => inner.IsAlive;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
		{
			_writeCount++;
			if (_writeCount >= failAfterWrites)
			{
				throw new DeviceConnectionException("Writing to the device failed because the connection was closed.");
			}

			return inner.WriteAsync(data, cancellationToken);
		}

		public string ReadAvailable() => inner.ReadAvailable();

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
			inner.WaitForDataAsync(timeout, cancellationToken);

		public ValueTask DisposeAsync() => inner.DisposeAsync();
	}
}
