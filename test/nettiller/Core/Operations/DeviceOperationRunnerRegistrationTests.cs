// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental operation runner

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// How <c>AddNetTiller</c> registers the runner: one per credential domain, replaceable, and disposed with its pooled connections by either kind of disposal of the container.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOperationRunnerRegistrationTests
{
	private const string DOMAIN = "lab";

	/// <summary>
	/// Verifies that each domain has a runner of its own, one for the container, and that the operations of a keyed one carry its domain.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_RegistersARunnerForEachDomain()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		ServiceCollection services = new();
		_ = services.AddSingleton(rig.Sinks.Audit);
		_ = services.AddNetTiller(static options => options.DeviceType = "linux");
		_ = services.AddNetTiller(static options => options.DeviceType = "linux", DOMAIN);
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IDeviceOperationRunner unkeyed = provider.GetRequiredService<IDeviceOperationRunner>();
		IDeviceOperationRunner keyed = provider.GetRequiredKeyedService<IDeviceOperationRunner>(DOMAIN);
		_ = await keyed.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, TestContext.Current.CancellationToken);

		// Assert
		Assert.NotSame(unkeyed, keyed);
		Assert.Same(unkeyed, provider.GetRequiredService<IDeviceOperationRunner>());
		Assert.Equal(DOMAIN, Assert.Single(rig.Sinks.AuditEvents).CredentialDomain);
	}

	/// <summary>
	/// Verifies that a runner that the application registered keeps its place.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_KeepsTheRunnerOfTheApplication()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		IDeviceOperationRunner own = rig.Runner;
		ServiceCollection services = new();
		_ = services.AddSingleton(own);
		_ = services.AddNetTiller();
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IDeviceOperationRunner resolved = provider.GetRequiredService<IDeviceOperationRunner>();

		// Assert
		Assert.Same(own, resolved);
	}

	/// <summary>
	/// Verifies that a synchronous disposal of the container closes the pooled endpoint connections and gives their slots back.
	/// </summary>
	[Fact]
	public async Task Dispose_OfTheContainer_ReleasesThePooledConnections()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		CancellationToken testToken = TestContext.Current.CancellationToken;
		ServiceProvider services = rig.Build();
		DeviceEndpointRequest request = rig.NewRequest() with { Reuse = true };
		_ = await services.GetRequiredService<IDeviceOperationRunner>().RunAsync(request, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, testToken);

		// Act
#pragma warning disable CA1849 // the synchronous disposal is what is tested
		services.Dispose();
#pragma warning restore CA1849

		// Assert
		await using DeviceEndpointLease next = await rig.Runner.OpenEndpointAsync(rig.NewRequest(), testToken);
		Assert.NotNull(next);
	}
}
