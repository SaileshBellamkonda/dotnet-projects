// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerCommandStepsTests
{
	#region TestConnectionV2Async

	/// <summary>
	/// Verifies that a successful probe maps every field and scrubs the prompt.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_Connected_MapsResult()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnTestConnection = target => Task.FromResult(new DeviceProbeResult
			{
				Connected = true,
				Host = target.Host,
				Port = 22,
				DeviceType = "cisco_ios",
				Prompt = "r1#",
				ServerVersion = "SSH-2.0-Cisco-1.25",
				HostKeyName = "ssh-ed25519",
				HostKeyFingerprintSha256 = "abc123",
				Duration = TimeSpan.FromMilliseconds(80),
			}),
		};
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceProbeResultV2 result = await steps.TestConnectionV2Async(new DeviceProbeRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Connected);
		Assert.Equal(TestHarness.HOST, result.Host);
		Assert.Equal(22, result.Port);
		Assert.Equal("cisco_ios", result.DeviceType);
		Assert.Equal("r1#", result.Prompt);
		Assert.Equal("SSH-2.0-Cisco-1.25", result.ServerVersion);
		Assert.Equal("ssh-ed25519", result.HostKeyName);
		Assert.Equal("abc123", result.HostKeyFingerprintSha256);
		Assert.Null(result.ErrorCode);
		Assert.Equal(TimeSpan.FromMilliseconds(80), result.Duration);
	}

	/// <summary>
	/// Verifies that a failure Core reports in its result is mapped from the error kind, with the message scrubbed.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_CoreReportsFailure_MapsErrorKind()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnTestConnection = target => Task.FromResult(new DeviceProbeResult
			{
				Connected = false,
				Host = target.Host,
				Port = 2200,
				ErrorKind = nameof(DeviceHostKeyException),
				Error = $"host key mismatch, pass {TestHarness.PASSWORD}",
				HostKeyFingerprintSha256 = "def456",
			}),
		};
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceProbeResultV2 result = await steps.TestConnectionV2Async(new DeviceProbeRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(2200, result.Port);
		Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, result.ErrorCode);
		Assert.Equal("host key mismatch, pass ***", result.Error);
		Assert.Equal("def456", result.HostKeyFingerprintSha256);
	}

	/// <summary>
	/// Verifies that a transport failure the client throws is returned as a disconnected result, like the SSH probe.
	/// </summary>
	[Theory]
	[InlineData(typeof(DeviceConnectionException), DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData(typeof(DeviceAuthenticationException), DeviceErrorCodes.AUTH_FAILED)]
	[InlineData(typeof(DeviceHostKeyException), DeviceErrorCodes.HOST_KEY_REJECTED)]
	[InlineData(typeof(DeviceConnectTimeoutException), DeviceErrorCodes.TIMEOUT)]
	[InlineData(typeof(DeviceBusyException), DeviceErrorCodes.DEVICE_BUSY)]
	public async Task TestConnectionV2Async_TransportFailureThrown_ReturnsDisconnectedResult(Type exceptionType, string expectedCode)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnTestConnection = _ => throw (Exception)Activator.CreateInstance(exceptionType, "cannot connect")! };
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceProbeResultV2 result = await steps.TestConnectionV2Async(new DeviceProbeRequestV2(new DeviceConnectionOverrideV2(Port: 2222)), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(TestHarness.HOST, result.Host);
		Assert.Equal(2222, result.Port);
		Assert.Equal("cisco_ios", result.DeviceType);
		Assert.Equal(expectedCode, result.ErrorCode);
		Assert.Equal("cannot connect", result.Error);
	}

	/// <summary>
	/// Verifies that a configuration-level failure still throws, as the SSH probe does.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_ConfigurationFailure_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnTestConnection = _ => throw new DeviceUnsupportedException("unknown device type") };
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.TestConnectionV2Async(new DeviceProbeRequestV2(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a lease store that cannot be reached fails the probe step and is not returned as a disconnected result: the device was never contacted, so the result must not say it is down.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_LeaseStoreUnavailable_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnTestConnection = _ => throw new DeviceLeaseStoreException("The lease store could not be reached, so no lease was granted.") };
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.TestConnectionV2Async(new DeviceProbeRequestV2(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:LeaseStoreUnavailable]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a disabled override throws rather than returning a disconnected result.
	/// </summary>
	[Fact]
	public async Task TestConnectionV2Async_OverrideDisabled_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerCommandSteps steps = TestHarness.Commands(client, stepOptions: TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false));

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.TestConnectionV2Async(new DeviceProbeRequestV2(new DeviceConnectionOverrideV2("other")), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Probes);
	}

	#endregion

	#region DetectDeviceTypeV2Async

	/// <summary>
	/// Verifies that a successful detection maps the best match, accuracy, and ranked candidates.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_Success_MapsResult()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnDetectDeviceType = _ => Task.FromResult(new DeviceTypeDetectionResult(
				[new DeviceTypeMatch("cisco_ios", 95), new DeviceTypeMatch("linux", 0)],
				"cisco_ios",
				95)),
		};
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceDetectResultV2 result = await steps.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Connected);
		Assert.Equal(TestHarness.HOST, result.Host);
		Assert.Equal("cisco_ios", result.BestMatch);
		Assert.Equal(95, result.BestAccuracy);
		Assert.NotNull(result.Candidates);
		Assert.Equal(2, result.Candidates.Count);
		Assert.Equal("cisco_ios", result.Candidates[0].DeviceType);
		Assert.Equal(95, result.Candidates[0].Accuracy);
		Assert.Null(result.ErrorCode);
		Assert.Single(client.Detections);
	}

	/// <summary>
	/// Verifies that a run with no matching candidate maps to a connected result with a <see langword="null"/> best match.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_NothingMatched_ReturnsConnectedWithNullBestMatch()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnDetectDeviceType = _ => Task.FromResult(new DeviceTypeDetectionResult([], null, 0)) };
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceDetectResultV2 result = await steps.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Connected);
		Assert.Null(result.BestMatch);
		Assert.Equal(0, result.BestAccuracy);
		Assert.Empty(result.Candidates!);
	}

	/// <summary>
	/// Verifies that a transport failure the client throws is returned as a disconnected result, like the SSH probe.
	/// </summary>
	[Theory]
	[InlineData(typeof(DeviceConnectionException), DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData(typeof(DeviceAuthenticationException), DeviceErrorCodes.AUTH_FAILED)]
	[InlineData(typeof(DeviceHostKeyException), DeviceErrorCodes.HOST_KEY_REJECTED)]
	[InlineData(typeof(DeviceConnectTimeoutException), DeviceErrorCodes.TIMEOUT)]
	[InlineData(typeof(DeviceBusyException), DeviceErrorCodes.DEVICE_BUSY)]
	public async Task DetectDeviceTypeV2Async_TransportFailureThrown_ReturnsDisconnectedResult(Type exceptionType, string expectedCode)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnDetectDeviceType = _ => throw (Exception)Activator.CreateInstance(exceptionType, "cannot connect")! };
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		DeviceDetectResultV2 result = await steps.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(new DeviceConnectionOverrideV2(Port: 2222)), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(TestHarness.HOST, result.Host);
		Assert.Equal(2222, result.Port);
		Assert.Equal(expectedCode, result.ErrorCode);
		Assert.Equal("cannot connect", result.Error);
		Assert.Null(result.BestMatch);
	}

	/// <summary>
	/// Verifies that a configuration-level failure still throws, as the SSH probe does.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_ConfigurationFailure_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnDetectDeviceType = _ => throw new DeviceUnsupportedException("unknown device type") };
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a lease store that cannot be reached fails the detection step and is not returned as a disconnected result: the device was never contacted.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_LeaseStoreUnavailable_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnDetectDeviceType = _ => throw new DeviceLeaseStoreException("The lease store could not be reached, so no lease was granted.") };
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:LeaseStoreUnavailable]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a disabled override throws rather than returning a disconnected result.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_OverrideDisabled_Throws()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerCommandSteps steps = TestHarness.Commands(client, stepOptions: TestHarness.StepOptions(o => o.AllowRequestConnectionOverride = false));

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(new DeviceConnectionOverrideV2("other")), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Detections);
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> request throws <see cref="ArgumentNullException"/> before the client is called.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeV2Async_NullRequest_ThrowsArgumentNullException()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerCommandSteps steps = TestHarness.Commands(client);

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => steps.DetectDeviceTypeV2Async(null!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		Assert.Empty(client.Detections);
	}

	#endregion
}
