// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// Puts a <see cref="SapGuiMock"/> into a service collection.
/// </summary>
public static class SapGuiMockServiceCollectionExtensions
{
	/// <summary>
	/// Replaces the connector and the STA dispatcher with those of the mock.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="mock">The mock.</param>
	/// <returns>The service collection.</returns>
	/// <remarks>
	/// <para>
	/// The registration wins whether it comes before or after <c>AddSapGuiScripting</c>. The caller keeps the ownership of the mock and disposes it.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddSapGuiMock(this IServiceCollection services, SapGuiMock mock)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(mock);

		services.RemoveAll<ISapGuiConnector>();
		services.RemoveAll<ISapGuiStaDispatcher>();
		services.AddSingleton(mock.Connector);
		services.AddSingleton(mock.Dispatcher);
		return services;
	}
}
