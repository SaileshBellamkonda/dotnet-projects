// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of how <c>AddNetTiller</c> registers the telemetry: one hub, one instrument set and one health service per provider, on the meter factory of the host when there is one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerTelemetryRegistrationTests
{
	/// <summary>
	/// Verifies that the telemetry, the instruments and the health are singletons and are the same objects wherever they are resolved from.
	/// </summary>
	[Fact]
	public void AddNetTiller_RegistersOneTelemetryOneMetricsAndOneHealth()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		NetTillerTelemetry telemetry = provider.GetRequiredService<NetTillerTelemetry>();

		// Assert
		Assert.Same(telemetry, provider.GetRequiredService<NetTillerTelemetry>());
		Assert.Same(telemetry.Metrics, provider.GetRequiredService<NetTillerMetrics>());
		Assert.Same(telemetry.Health, provider.GetRequiredService<NetTillerHealth>());
	}

	/// <summary>
	/// Verifies that registering twice (a second credential domain) adds nothing.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledForASecondDomain_DoesNotDuplicateTheTelemetry()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		services.AddNetTiller();
		services.AddNetTiller(serviceKey: "lab");

		// Assert
		Assert.Equal(1, services.Count(static d => d.ServiceType == typeof(NetTillerTelemetry)));
		Assert.Equal(1, services.Count(static d => d.ServiceType == typeof(NetTillerMetrics)));
		Assert.Equal(1, services.Count(static d => d.ServiceType == typeof(NetTillerHealth)));
	}

	/// <summary>
	/// Verifies that the meter factory of the host is used when there is one.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithAMeterFactory_CreatesTheMeterThroughIt()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		ServiceCollection services = new();
		services.AddSingleton<IMeterFactory>(factory);
		services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		NetTillerTelemetry telemetry = provider.GetRequiredService<NetTillerTelemetry>();

		// Assert
		Assert.Same(factory, telemetry.Meter.Scope);
		Assert.Equal("GoldBull.NetTiller", telemetry.Meter.Name);
	}

	/// <summary>
	/// Verifies that the registered health reads the registered clock.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithATimeProvider_TheHealthUsesIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(time);
		services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		NetTillerHealthSnapshot snapshot = provider.GetRequiredService<NetTillerHealth>().GetSnapshot();

		// Assert
		Assert.Equal(time.GetUtcNow(), snapshot.CapturedAt);
	}
}
