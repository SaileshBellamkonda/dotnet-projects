// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// Tests of what a <see cref="NetTillerOperationScope"/> tells the health counters about the credential domain of an operation: a success, a failure of the domain, and the outcomes that are not a failure of the domain.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerOperationScopeDomainActivityTests : IDisposable
{
	private readonly TelemetryMeterFactory _factory = new();

	private readonly ManualTimeProvider _time = new();

	private readonly NetTillerTelemetry _telemetry;

	public NetTillerOperationScopeDomainActivityTests()
	{
		_telemetry = new NetTillerTelemetry(_factory, _time);
	}

	/// <inheritdoc/>
	public void Dispose() => _factory.Dispose();

	private NetTillerOperationScope Start(string? domain) =>
		_telemetry.StartOperation(NetTillerOperation.Command, new NetTillerOperationContext("device.example.test", 22, "linux", "ssh", CredentialDomain: domain));

	/// <summary>
	/// Verifies that a successful operation is the success of its credential domain.
	/// </summary>
	[Fact]
	public void Succeeded_NotesTheSuccessOfTheDomain()
	{
		// Arrange
		using NetTillerOperationScope scope = Start("lab");

		// Act
		scope.Succeeded();

		// Assert
		(long success, long failure) = _telemetry.HealthCounters.DomainActivity("lab");
		Assert.Equal(_time.GetUtcNow().UtcTicks, success);
		Assert.Equal(0, failure);
	}

	/// <summary>
	/// Verifies that a failed operation is a failure of its credential domain, whether the scope is told or is disposed without an outcome.
	/// </summary>
	/// <param name="told">Whether the failure is reported to the scope; otherwise the scope is disposed first.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Failed_NotesTheFailureOfTheDomain(bool told)
	{
		// Arrange
		NetTillerOperationScope scope = Start("lab");

		// Act
		if (told)
		{
			scope.Failed(new DeviceAuthenticationException("rejected"));
		}

		scope.Dispose();

		// Assert
		(long success, long failure) = _telemetry.HealthCounters.DomainActivity("lab");
		Assert.Equal(0, success);
		Assert.Equal(_time.GetUtcNow().UtcTicks, failure);
	}

	/// <summary>
	/// Verifies that a failure is noted for the default domain when the operation has no credential domain.
	/// </summary>
	[Fact]
	public void Failed_WithoutACredentialDomain_NotesTheDefaultDomain()
	{
		// Arrange
		using NetTillerOperationScope scope = Start(null);

		// Act
		scope.Failed(new DeviceReadTimeoutException("no prompt"));

		// Assert
		Assert.NotEqual(0, _telemetry.HealthCounters.DomainActivity(null).Failure);
		Assert.Equal((0L, 0L), _telemetry.HealthCounters.DomainActivity("lab"));
	}

	/// <summary>
	/// Verifies that a cancelled, a busy and an unsupported operation are not failures of the domain.
	/// </summary>
	[Fact]
	public void Failed_WhenCanceledBusyOrUnsupported_NotesNothing()
	{
		// Arrange
		Exception[] failures = [new OperationCanceledException(), new DeviceBusyException("busy"), new DeviceUnsupportedException("unsupported")];

		// Act
		foreach (Exception failure in failures)
		{
			using NetTillerOperationScope scope = Start("lab");
			scope.Failed(failure);
		}

		// Assert
		Assert.Equal((0L, 0L), _telemetry.HealthCounters.DomainActivity("lab"));
	}
}
