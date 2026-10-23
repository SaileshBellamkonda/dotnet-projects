// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the registration that the live tiers use to retry refused logins (<c>AddRefusedLoginRetry</c> of the test kit), which no gate runs with a lab.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefusedLoginRetryRegistrationTests
{
	/// <summary>
	/// Verifies that the wrapper replaces the registered session factory and keeps its lifetime.
	/// </summary>
	/// <param name="lifetime">The lifetime of the registered factory.</param>
	[Theory]
	[InlineData(ServiceLifetime.Singleton)]
	[InlineData(ServiceLifetime.Scoped)]
	[InlineData(ServiceLifetime.Transient)]
	public void AddRefusedLoginRetry_KeepsTheLifetimeOfTheRegisteredFactory(ServiceLifetime lifetime)
	{
		// Arrange
		ServiceCollection services = new();
		services.Add(ServiceDescriptor.Describe(typeof(IDeviceSessionFactory), static _ => new UnusedFactory(), lifetime));

		// Act
		_ = services.AddRefusedLoginRetry();

		// Assert
		ServiceDescriptor registered = Assert.Single(services);
		Assert.Equal(lifetime, registered.Lifetime);
		using ServiceProvider provider = services.BuildServiceProvider();
		using IServiceScope scope = provider.CreateScope();
		_ = Assert.IsType<RefusedLoginRetryFactory>(scope.ServiceProvider.GetRequiredService<IDeviceSessionFactory>());
	}

	private sealed class UnusedFactory : IDeviceSessionFactory
	{
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
