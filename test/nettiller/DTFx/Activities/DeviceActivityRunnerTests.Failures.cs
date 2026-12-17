// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;

using GoldBull.NetTiller.Core.Telemetry;
using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

public sealed partial class DeviceActivityRunnerTests
{
	#region Failure log

	/// <summary>
	/// Verifies that a failed run is reported by one warning that names the operation, the code, the device type and the device that the target names, as the failures of the built-in activities are, and that it holds no exception and no text of the failure.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheBodyFails_LogsOneWarningNamingTheOperationTheDeviceTypeAndTheDevice()
	{
		// Arrange
		CapturingLogger capture = new();
		DeviceActivityRunner runner = Runner(TestHarness.Executor(logger: capture));
		DeviceTarget target = new(TestHarness.HOST, DeviceType: "cisco_ios");

		// Act
		_ = await Assert.ThrowsAsync<DurableTaskFailureException>(() => runner.RunAsync<string>("Sample/Echo", target, static _ => throw new DeviceConnectionException("connection refused"), _reads)).ConfigureAwait(true);

		// Assert
		CapturedLog logged = Assert.Single(capture.Entries);
		Assert.Equal(LogLevel.Warning, logged.Level);
		Assert.Null(logged.Exception);
		Assert.Equal("NetTiller activity sample.echo failed. Code=ConnectFailed, DeviceType=cisco_ios, Device=10.0.0.1:22, Error=DeviceConnectionException.", logged.Message);
	}

	/// <summary>
	/// Verifies that a failed run whose target names no device type is reported with the device type that the credential domain is configured with, as the failures of the built-in activities are.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheTargetNamesNoDeviceType_LogsTheDeviceTypeOfTheDomain()
	{
		// Arrange
		CapturingLogger capture = new();
		DeviceActivityRunner runner = Runner(TestHarness.Executor(coreOptions: TestHarness.CoreOptions(static options => options.DeviceType = "juniper_junos"), logger: capture));

		// Act
		_ = await Assert.ThrowsAsync<DurableTaskFailureException>(() => runner.RunAsync<string>("Sample/Echo", _target, static _ => throw new DeviceConnectionException("connection refused"), _reads)).ConfigureAwait(true);

		// Assert
		Assert.Equal("NetTiller activity sample.echo failed. Code=ConnectFailed, DeviceType=juniper_junos, Device=10.0.0.1:22, Error=DeviceConnectionException.", Assert.Single(capture.Entries).Message);
	}

	/// <summary>
	/// Verifies that a failure that the activity creates for a target that names no device type is reported with the device type that the credential domain is configured with.
	/// </summary>
	[Fact]
	public void CreateFailure_WhenTheTargetNamesNoDeviceType_LogsTheDeviceTypeOfTheDomain()
	{
		// Arrange
		CapturingLogger capture = new();
		DeviceActivityRunner runner = Runner(TestHarness.Executor(coreOptions: TestHarness.CoreOptions(static options => options.DeviceType = "juniper_junos"), logger: capture));

		// Act
		_ = runner.CreateFailure("Sample/Echo", _target, DeviceErrorCodes.TIMEOUT, "slow", deviceMayHaveChanged: false);

		// Assert
		Assert.Equal("NetTiller activity sample.echo failed. Code=Timeout, DeviceType=juniper_junos, Device=10.0.0.1:22, Error=None.", Assert.Single(capture.Entries).Message);
	}

	/// <summary>
	/// Verifies that a failure that the activity creates is reported like a failed run, with the cause named by its type only, and that a failure without a target names no device.
	/// </summary>
	[Fact]
	public void CreateFailure_LogsOneWarningNamingTheOperationTheDeviceAndTheCauseType()
	{
		// Arrange
		CapturingLogger capture = new();
		DeviceActivityRunner runner = Runner(TestHarness.Executor(logger: capture));
		DeviceTarget target = new(TestHarness.HOST, DeviceType: "cisco_ios");

		// Act
		_ = runner.CreateFailure("Sample/Audit/Write", target, DeviceErrorCodes.CONFIG_REJECTED, "the line was refused", deviceMayHaveChanged: true, new IOException("secret"));
		_ = runner.CreateFailure("Sample/Echo", null, DeviceErrorCodes.TIMEOUT, "slow", deviceMayHaveChanged: false);

		// Assert
		Assert.Equal(
			[
				"NetTiller activity sample.audit.write failed. Code=ConfigRejected, DeviceType=cisco_ios, Device=10.0.0.1:22, Error=IOException.",
				"NetTiller activity sample.echo failed. Code=Timeout, DeviceType=unspecified, Device=unspecified, Error=None.",
			],
			capture.Entries.Select(static entry => entry.Message));
		Assert.All(capture.Entries, static entry => Assert.Equal(LogLevel.Warning, entry.Level));
	}

	#endregion

	#region CreateFailure

	/// <summary>
	/// Verifies that a failure that the activity creates carries the token for a device that may have changed only when it says so, and that it has the code and the message that were given.
	/// </summary>
	/// <param name="mayHaveChanged">Whether the device may have changed.</param>
	/// <param name="prefix">The reason that is expected to start the failure.</param>
	[Theory]
	[InlineData(true, "[NT:ConfigRejected] [NT:Rollback=Unknown] the line was refused")]
	[InlineData(false, "[NT:ConfigRejected] the line was refused")]
	public void CreateFailure_CarriesTheTokenOnlyWhenTheDeviceMayHaveChanged(bool mayHaveChanged, string prefix)
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		DurableTaskFailureException failure = runner.CreateFailure("Sample/Audit/Write", _target, DeviceErrorCodes.CONFIG_REJECTED, "the line was refused", mayHaveChanged);

		// Assert
		Assert.Equal(prefix, failure.Message);
		Assert.Null(failure.InnerException);
	}

	/// <summary>
	/// Verifies that the message of a failure is scrubbed and bounded, and that a token in it cannot pass for the token of the reason.
	/// </summary>
	[Fact]
	public void CreateFailure_ScrubsAndBoundsTheMessage()
	{
		// Arrange
		DeviceActivityRunner runner = Runner();
		string message = $"{TestHarness.PASSWORD} [NT:Rollback=RolledBack] {new string('x', 2_000)}";

		// Act
		DurableTaskFailureException failure = runner.CreateFailure("Sample/Echo", _target, DeviceErrorCodes.UNKNOWN, message, deviceMayHaveChanged: false);

		// Assert
		Assert.DoesNotContain(TestHarness.PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Contains("[NT.Rollback=RolledBack]", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(failure.Message.Length <= "[NT:Unknown] ".Length + 1_024);
	}

	/// <summary>
	/// Verifies that only the name of the type of the cause is kept, as the details of the failure, and that the failure has no details without a cause.
	/// </summary>
	[Fact]
	public void CreateFailure_KeepsOnlyTheTypeNameOfTheCause()
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		DurableTaskFailureException withCause = runner.CreateFailure("Sample/Echo", _target, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false, new IOException("secret from the device"));
		DurableTaskFailureException withoutCause = runner.CreateFailure("Sample/Echo", null, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false);

		// Assert
		Assert.Equal("System.IO.IOException", withCause.Details);
		Assert.Null(withCause.InnerException);
		Assert.True(string.IsNullOrEmpty(withoutCause.Details));
	}

	/// <summary>
	/// Verifies that a code that is not one of the codes of the activities is refused without repeating it, whatever it is: unknown or missing.
	/// </summary>
	/// <param name="code">The code.</param>
	[Theory]
	[InlineData("Bogus")]
	[InlineData(null)]
	public void CreateFailure_RefusesACodeThatIsNotKnown(string? code)
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => runner.CreateFailure("Sample/Echo", _target, code!, "x", deviceMayHaveChanged: false));

		// Assert
		Assert.Equal("The code is not one of the error codes of the activities. (Parameter 'code')", refused.Message);
	}

	/// <summary>
	/// Verifies that a name that was not contributed is refused without repeating it; a name that differs only in case is another name.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("Other/Secret-Name")]
	[InlineData("sample/echo")]
	[InlineData("SAMPLE/AUDIT/WRITE")]
	public void CreateFailure_RefusesAnActivityNameThatWasNotContributed(string name)
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => runner.CreateFailure(name, _target, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false));

		// Assert
		Assert.Equal("The activity name is not one that this registration contributed. (Parameter 'activityName')", refused.Message);
	}

	/// <summary>
	/// Verifies that a missing name is refused.
	/// </summary>
	[Fact]
	public void CreateFailure_RefusesAMissingActivityName()
	{
		// Arrange
		DeviceActivityRunner runner = Runner();

		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(() => runner.CreateFailure(null!, _target, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false));

		// Assert
		Assert.Equal("activityName", refused.ParamName);
	}

	#endregion
}
