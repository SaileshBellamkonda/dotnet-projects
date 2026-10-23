// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the paths a configuration send takes when something goes wrong: a reply past the output limit, a candidate that is not clean, a discard next to a commit line, and a cancellation during the cleanup.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigFailurePathTests
{
	private const string REJECTED = "set bad line";

	private static readonly ConfigOptions _discard = new() { CommitAfter = true, DiscardCandidateOnError = true, ErrorPattern = "syntax error" };

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that the reply to a line that passes the output limit fails with the number of lines that had been written.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheReplyOfALinePassesTheOutputLimit_SaysHowManyLinesWereWritten()
	{
		// Arrange
		PlatformDescriptor descriptor = VendorDescriptors.CiscoIos();
		ScriptedDeviceTransport transport = Device("router#");
		// The echo comes by itself, so that it is the reply that follows which passes the limit.
		_ = transport.On("hostname a\n", [new ScriptChunk("hostname a\r\n"), new ScriptChunk(new string('x', 2000) + "\r\nrouter#", TimeSpan.FromMilliseconds(100))]);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = descriptor.Name,
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			DriverRegistry = DescriptorDriver.RegistryOf(descriptor),
			MaxBufferedOutputLength = 1000,
		};
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Act
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(
			() => session.SendConfigAsync(["hostname a"], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false }, Ct));

		// Assert
		Assert.Contains("1 configuration line(s) had already been written", failure.Message, StringComparison.Ordinal);
		Assert.Equal(1, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a send refused because the candidate is not clean, after which the configuration mode cannot be left, leaves the session unusable and writes no line.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheCandidateIsDirtyAndTheModeCannotBeLeft_GivesUpTheSession()
	{
		// Arrange
		JunosScript device = new();
		device.SeedPending("set system host-name other");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		_ = transport.OnRegex("^exit configuration-mode\n$", _ => [new ScriptChunk("exit configuration-mode\r\n" + device.Prompt)]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["set system host-name lab2"], _discard, Ct));

		// Assert
		Assert.False(session.IsShellStateKnown);
		Assert.DoesNotContain("set system host-name lab2\n", transport.Writes);
		Assert.Empty(device.Rollbacks);
	}

	/// <summary>
	/// Verifies that a confirmed discard after a commit line says that lines may have been committed. The request check refuses such a line, so the caller's list is changed after it passed.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenACommitLineWasSentBeforeAConfirmedDiscard_DoesNotClaimThatNothingIsHeld()
	{
		// Arrange
		JunosScript device = new();
		device.RejectedConfig.Add(REJECTED);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		List<string> lines = ["set system host-name lab2", REJECTED];
		Intercept(transport, "configure\n", () => lines[0] = "commit");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(lines, _discard, Ct));

		// Assert
		Assert.Contains("a line of this send may have committed", failure.Message, StringComparison.Ordinal);
		Assert.Equal(["rollback 0"], device.Rollbacks);
	}

	/// <summary>
	/// Verifies that a cancellation during the discard that follows a rejected line reaches the caller as a cancellation.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenCancelledDuringTheDiscard_EndsAsCancelled()
	{
		// Arrange
		JunosScript device = new();
		device.RejectedConfig.Add(REJECTED);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Intercept(transport, "rollback 0\n", cancellation.Cancel);

		// Act and assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.SendConfigAsync([REJECTED], _discard, cancellation.Token));
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a cancellation while the configuration mode is left after a rejected line reaches the caller as a cancellation.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenCancelledWhileLeavingAfterARejectedLine_EndsAsCancelled()
	{
		// Arrange
		JunosScript device = new();
		device.RejectedConfig.Add(REJECTED);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Intercept(transport, "exit configuration-mode\n", cancellation.Cancel);

		// Act and assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.SendConfigAsync([REJECTED], new ConfigOptions { ErrorPattern = "syntax error" }, cancellation.Token));
		Assert.False(session.IsShellStateKnown);
	}

	private ScriptedDeviceTransport Device(string prompt)
	{
		ScriptedDeviceTransport transport = new(_time, prompt);
		_ = transport.Emit(prompt);
		return transport;
	}

	// Runs an action when the device is given a text, and lets the device answer as it would have.
	private static void Intercept(ScriptedDeviceTransport transport, string write, Action action)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> device = transport.Responder!;
		transport.Responder = text =>
		{
			if (text == write)
			{
				action();
			}

			return device(text);
		};
	}
}
