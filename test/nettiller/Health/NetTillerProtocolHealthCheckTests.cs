// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests use the experimental per-protocol health checks and endpoint test kit

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The check of an endpoint protocol: how it grades the share of failed calls, and its registrations, one for each protocol that a registry lists.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerProtocolHealthCheckTests
{
	private const string PROTOCOL = "echo";

	/// <summary>
	/// Verifies that the check is unhealthy from the threshold of failed calls on, once the window holds enough calls.
	/// </summary>
	/// <param name="calls">The calls within the window.</param>
	/// <param name="failed">The calls that failed.</param>
	/// <param name="expected">The status.</param>
	[Theory]
	[InlineData(0, 0, HealthStatus.Healthy)]
	[InlineData(9, 9, HealthStatus.Healthy)]
	[InlineData(10, 4, HealthStatus.Healthy)]
	[InlineData(10, 5, HealthStatus.Unhealthy)]
	[InlineData(200, 200, HealthStatus.Unhealthy)]
	public async Task CheckHealthAsync_GradesTheShareOfFailedCalls(long calls, long failed, HealthStatus expected)
	{
		// Arrange
		using HealthCheckRig rig = new();
		rig.Source.Snapshot = WithCalls(rig, calls, failed);
		NetTillerProtocolHealthCheck check = new(rig.Source, rig.Options, PROTOCOL);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(check);

		// Assert
		Assert.Equal(expected, result.Status);
		Assert.Equal(expected == HealthStatus.Healthy ? NetTillerProtocolHealthCheck.HEALTHY : NetTillerProtocolHealthCheck.FAILING, result.Description);
		Assert.Equal(calls, result.Data["windowCalls"]);
		Assert.Equal(failed, result.Data["windowFailedCalls"]);
	}

	/// <summary>
	/// Verifies that the threshold and the minimum are those of the options, and that the window of the options is the one read.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_JudgesByTheOptions()
	{
		// Arrange
		using HealthCheckRig rig = new(static options =>
		{
			options.ProtocolMinimumCalls = 2;
			options.ProtocolFailureUnhealthyPercent = 100;
			options.Window = TimeSpan.FromMinutes(1);
		});
		NetTillerProtocolHealthCheck check = new(rig.Source, rig.Options, PROTOCOL);

		// Act
		rig.Source.Snapshot = WithCalls(rig, 2, 1);
		HealthCheckResult below = await HealthCheckRig.Run(check);
		rig.Source.Snapshot = WithCalls(rig, 2, 2);
		HealthCheckResult at = await HealthCheckRig.Run(check);

		// Assert
		Assert.Equal(HealthStatus.Healthy, below.Status);
		Assert.Equal(HealthStatus.Unhealthy, at.Status);
		Assert.Equal([TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1)], rig.Source.Windows);
	}

	/// <summary>
	/// Verifies that options that are not valid make the check report the failure status and say so.
	/// </summary>
	/// <param name="minimum">The minimum of calls.</param>
	/// <param name="percent">The share in percent.</param>
	[Theory]
	[InlineData(0, 50)]
	[InlineData(1, 0)]
	[InlineData(1, 101)]
	public async Task CheckHealthAsync_WithInvalidOptions_SaysSo(int minimum, int percent)
	{
		// Arrange
		using HealthCheckRig rig = new(options =>
		{
			options.ProtocolMinimumCalls = minimum;
			options.ProtocolFailureUnhealthyPercent = percent;
		});

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(new NetTillerProtocolHealthCheck(rig.Source, rig.Options, PROTOCOL), HealthStatus.Degraded);

		// Assert
		Assert.Equal(HealthStatus.Degraded, result.Status);
		Assert.Equal(NetTillerHealthResult.INVALID_OPTIONS, result.Description);
	}

	/// <summary>
	/// Verifies that each protocol that the registries list gets one check, and that a check follows the calls of the operation runner to its protocol.
	/// </summary>
	[Fact]
	public async Task CreateProtocolRegistrations_GivesOneCheckPerProtocol_ThatFollowsTheRunner()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		InMemoryEndpointDevice device = new InMemoryEndpointDevice().Reply(static _ => true, "reply-fake");
		DeviceEndpointDescriptor echo = new() { Key = PROTOCOL, DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token };
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "linux")
			.AddEndpointProtocol("Tests", echo)
			.AddEndpointProtocol("Tests", new DeviceEndpointDescriptor { Key = "quiet", DefaultPort = 9 })
			.ConfigureObservability(static observability => observability.AddHealthChecks(static options => options.ProtocolMinimumCalls = 1));
		await using ServiceProvider provider = services.BuildServiceProvider();
		IDeviceEndpointRegistry registry = provider.GetRequiredService<IDeviceEndpointRegistry>();
		IDeviceOperationRunner runner = provider.GetRequiredService<IDeviceOperationRunner>();
		DeviceEndpointRequest request = new()
		{
			Target = new DeviceTarget("dev-1") { Credentials = new DeviceCredentials { Token = "token-fake" } },
			Descriptor = echo,
			Connect = device.ConnectAsync,
		};
		DeviceOperationSpec read = new() { Name = "echo.get", Access = DeviceOperationAccess.Read, Summary = "echo get /a" };

		// Act: the registry is listed twice, as two domains with the same protocols would be.
		IReadOnlyList<HealthCheckRegistration> registrations = NetTillerHealthChecks.CreateProtocolRegistrations([registry, registry]);
		_ = await runner.RunAsync(request, read, static (_, _) => ValueTask.FromResult(0), testToken);
		HealthStatus[] healthy = await CheckAllAsync(provider, registrations);
		_ = await Assert.ThrowsAsync<DeviceReadException>(async () => await runner.RunAsync<int>(request, read, static (_, _) => throw new DeviceReadException("failure-fake"), testToken));
		HealthStatus[] failing = await CheckAllAsync(provider, registrations);

		// Assert
		Assert.Equal(["nettiller-protocol-echo", "nettiller-protocol-quiet"], registrations.Select(static registration => registration.Name));
		Assert.All(registrations, static registration => Assert.Equal([NetTillerHealthChecks.READY_TAG], registration.Tags));
		Assert.Equal([HealthStatus.Healthy, HealthStatus.Healthy], healthy);
		Assert.Equal([HealthStatus.Unhealthy, HealthStatus.Healthy], failing);
	}

	/// <summary>
	/// Verifies that the registrations can be added where the health check options are configured, and that the health check service runs them.
	/// </summary>
	[Fact]
	public async Task CreateProtocolRegistrations_AddedWhereTheOptionsAreConfigured_RunInTheHealthCheckService()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddLogging();
		_ = services.AddNetTiller(static options => options.DeviceType = "linux")
			.AddEndpointProtocol("Tests", new DeviceEndpointDescriptor { Key = PROTOCOL, DefaultPort = 7 })
			.ConfigureObservability(static observability => observability.AddHealthChecks());
		_ = services.AddHealthChecks();
		_ = services.AddOptions<HealthCheckServiceOptions>().Configure<IDeviceEndpointRegistry>(static (checks, registry) =>
		{
			foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateProtocolRegistrations([registry]))
			{
				checks.Registrations.Add(registration);
			}
		});
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		HealthReport report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync(TestContext.Current.CancellationToken);

		// Assert
		KeyValuePair<string, HealthReportEntry> entry = Assert.Single(report.Entries);
		Assert.Equal("nettiller-protocol-echo", entry.Key);
		Assert.Equal(HealthStatus.Healthy, entry.Value.Status);
	}

	/// <summary>
	/// Verifies that a registration whose services were not added reports the failure status and says what to add.
	/// </summary>
	[Fact]
	public async Task CreateProtocolRegistrations_WithoutTheServices_SaysWhatToAdd()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "linux").AddEndpointProtocol("Tests", new DeviceEndpointDescriptor { Key = PROTOCOL, DefaultPort = 7 });
		await using ServiceProvider provider = services.BuildServiceProvider();
		HealthCheckRegistration registration = Assert.Single(NetTillerHealthChecks.CreateProtocolRegistrations([provider.GetRequiredService<IDeviceEndpointRegistry>()]));

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(registration.Factory(provider));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, result.Status);
		Assert.Equal(NetTillerMissingHealthCheck.DESCRIPTION, result.Description);
	}

	private static async Task<HealthStatus[]> CheckAllAsync(IServiceProvider provider, IReadOnlyList<HealthCheckRegistration> registrations)
	{
		List<HealthStatus> statuses = [];
		foreach (HealthCheckRegistration registration in registrations)
		{
			statuses.Add((await HealthCheckRig.Run(registration.Factory(provider))).Status);
		}

		return [.. statuses];
	}

	private static NetTillerHealthSnapshot WithCalls(HealthCheckRig rig, long calls, long failed) => TestHealthSource.Idle(rig.Time.GetUtcNow()) with
	{
		ByProtocol = new Dictionary<string, ProtocolHealth>
		{
			[PROTOCOL] = new ProtocolHealth(PROTOCOL, ActiveEndpoints: 0, ActiveStreams: 0, Operations: calls, Failures: failed, ConnectFailures: 0, LastSuccess: null, LastFailure: null)
			{
				CallsWithin = calls,
				FailedCallsWithin = failed,
			},
		},
	};
}
