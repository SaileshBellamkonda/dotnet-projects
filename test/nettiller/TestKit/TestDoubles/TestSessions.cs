// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// Shorthand for opening sessions over scripted transports in tests.
/// </summary>
public static class TestSessions
{
	/// <summary>The login password used by <see cref="Options"/>.</summary>
	public const string PASSWORD = "login-p4ssword";

	/// <summary>The enable secret used by <see cref="Options"/>.</summary>
	public const string SECRET = "s3cret";

	/// <summary>Gets the cancellation token of the running test.</summary>
	public static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>Creates a scripted transport (a factory method keeps disposal analysis quiet: the session owns the transport).</summary>
	/// <param name="time">The fake clock.</param>
	/// <param name="prompt">The prompt printed by default responses.</param>
	/// <returns>A new transport.</returns>
	public static ScriptedDeviceTransport NewTransport(ManualTimeProvider time, string prompt = "router#") => new(time, prompt);

	/// <summary>Creates connection options for a scripted device.</summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="time">The fake clock.</param>
	/// <param name="username">The login user.</param>
	/// <param name="secret">The enable secret.</param>
	/// <param name="transcriptWriter">The session log writer.</param>
	/// <param name="transcriptRecordsWrites">Whether writes are recorded in the session log.</param>
	/// <param name="verifyCommandEchoOverride">The connection-wide echo verification override.</param>
	/// <param name="readTimeoutOverride">The read timeout override.</param>
	/// <param name="readTimeout">The default read timeout.</param>
	/// <param name="configReadTimeout">The default configuration read timeout.</param>
	/// <param name="outputParser">The output parser.</param>
	/// <param name="normalizeLineEndings">Whether the line ends of the device output are normalized.</param>
	/// <param name="enterSequence">The Enter key sequence override.</param>
	/// <param name="logger">The logger.</param>
	/// <param name="driverRegistry">The driver registry, or <see langword="null"/> for <see cref="AllDrivers.Registry"/>. A test that needs options without a registry builds them itself: the session has no registry of its own to fall back to.</param>
	/// <param name="transcriptSink">The sink that receives the transcript.</param>
	/// <param name="sessionId">The identifier of the session.</param>
	/// <param name="sessionCloseTimeout">The time a close may take before it is abandoned.</param>
	/// <param name="protocol">The descriptor of the session protocol that the scripted device stands in for; the SSH-like one when <see langword="null"/>. A device that logs in with a dialog in the session passes the Telnet-like one.</param>
	/// <param name="writeGate">The gate that judges the text the session writes for its caller; none when <see langword="null"/>, which is how a session that was built by hand is.</param>
	/// <returns>Options with fixed credentials, the fake clock and the descriptor of the session protocol.</returns>
	public static DeviceConnectionOptions Options(
		string deviceType,
		ManualTimeProvider time,
		string? username = "netops",
		string? secret = SECRET,
		TextWriter? transcriptWriter = null,
		bool transcriptRecordsWrites = false,
		bool? verifyCommandEchoOverride = null,
		TimeSpan? readTimeoutOverride = null,
		TimeSpan? readTimeout = null,
		TimeSpan? configReadTimeout = null,
		ICliOutputParser? outputParser = null,
		bool normalizeLineEndings = true,
		string? enterSequence = null,
		ILogger? logger = null,
		DeviceDriverRegistry? driverRegistry = null,
		ISessionTranscriptSink? transcriptSink = null,
		Guid? sessionId = null,
		TimeSpan? sessionCloseTimeout = null,
		TransportDescriptor? protocol = null,
		ISessionWriteGate? writeGate = null) =>
		new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = deviceType,
			Username = username,
			Password = PASSWORD,
			PrivilegedModeSecret = secret,
			TimeProvider = time,
			TranscriptWriter = transcriptWriter,
			TranscriptRecordsWrites = transcriptRecordsWrites,
			VerifyCommandEchoOverride = verifyCommandEchoOverride,
			ReadTimeoutOverride = readTimeoutOverride,
			ReadTimeout = readTimeout ?? TimeSpan.FromSeconds(10),
			ConfigReadTimeout = configReadTimeout ?? TimeSpan.FromSeconds(15),
			OutputParser = outputParser,
			NormalizeLineEndings = normalizeLineEndings,
			EnterSequence = enterSequence,
			Logger = logger,
			DriverRegistry = driverRegistry ?? AllDrivers.Registry,
			Transport = protocol ?? TransportDescriptor.ForSshLike(),
			TranscriptSink = transcriptSink,
			SessionId = sessionId,
			SessionCloseTimeout = sessionCloseTimeout ?? new NetTillerOptions().SessionCloseTimeout,
			WriteGate = writeGate,
		};

	/// <summary>Opens a prepared session over a scripted transport with default options.</summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="transport">The scripted device.</param>
	/// <param name="time">The fake clock.</param>
	/// <param name="protocol">The descriptor of the session protocol that the scripted device stands in for; the SSH-like one when <see langword="null"/>.</param>
	/// <returns>The session.</returns>
	public static Task<DeviceSession> OpenAsync(string deviceType, ScriptedDeviceTransport transport, ManualTimeProvider time, TransportDescriptor? protocol = null) =>
		DeviceSession.CreateAsync(transport, Options(deviceType, time, protocol: protocol), Token);

	/// <summary>Opens a prepared session over a scripted transport with explicit options.</summary>
	/// <param name="transport">The scripted device.</param>
	/// <param name="options">The connection options.</param>
	/// <returns>The session.</returns>
	public static Task<DeviceSession> OpenAsync(ScriptedDeviceTransport transport, DeviceConnectionOptions options) =>
		DeviceSession.CreateAsync(transport, options, Token);
}
