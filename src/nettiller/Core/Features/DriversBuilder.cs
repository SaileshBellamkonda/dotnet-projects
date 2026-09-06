// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The default <see cref="IDriversBuilder"/>, over the service collection and the service key of the builder that opens the scope.
/// </summary>
/// <remarks>
/// The builder holds no state of its own: every primitive works on the <see cref="DriverModel"/> of the service collection (<see cref="DriverOperations"/>), so the drivers are one set for the container whichever builder
/// opened the scope.
/// </remarks>
/// <param name="services">The service collection of the builder that opened the scope.</param>
/// <param name="name">The service key of the builder that opened the scope, or <see langword="null"/> for the default builder.</param>
internal sealed class DriversBuilder(IServiceCollection services, string? name) : ScopeBuilder(services, name), IDriversBuilder
{
	/// <inheritdoc/>
	public IDriversBuilder Add(string owner, DriverDefinition driver)
	{
		DriverOperations.AddDriver(this, owner, driver);
		return this;
	}

	/// <inheritdoc/>
	public IDriversBuilder Remove(string owner, string deviceType)
	{
		DriverOperations.RemoveDriver(this, owner, deviceType);
		return this;
	}

	/// <inheritdoc/>
	public IDriversBuilder RemoveGroup(string owner, string group)
	{
		DriverOperations.RemoveGroup(this, owner, group);
		return this;
	}

	/// <inheritdoc/>
	public IDriversBuilder Update(string owner, string deviceType, Func<DriverDefinition, DriverDefinition> change)
	{
		DriverOperations.UpdateDriver(this, owner, deviceType, change);
		return this;
	}
}
