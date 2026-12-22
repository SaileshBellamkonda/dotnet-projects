// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Remembers what one item registered, so that removing it takes out that and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// A package derives a marker type for its item, makes the registrations inside <see cref="Record"/> and registers the
/// marker under its own type. Services that several items share are registered outside of it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public abstract class SshFeatureRegistrations
{
	/// <summary>Finds the marker of an item.</summary>
	/// <typeparam name="TMarker">The marker type.</typeparam>
	/// <param name="services">The services.</param>
	/// <returns>The marker, or <see langword="null"/> when the item is not registered.</returns>
	public static TMarker? Find<TMarker>(IServiceCollection services)
		where TMarker : SshFeatureRegistrations => throw new NotImplementedException();

	/// <summary>Takes out what an item registered, and its marker.</summary>
	/// <typeparam name="TMarker">The marker type.</typeparam>
	/// <param name="services">The services.</param>
	/// <returns><see langword="true"/> when the item was registered.</returns>
	public static bool Remove<TMarker>(IServiceCollection services)
		where TMarker : SshFeatureRegistrations => throw new NotImplementedException();

	/// <summary>Runs registrations and remembers what they added.</summary>
	/// <param name="services">The services.</param>
	/// <param name="register">The registrations.</param>
	public void Record(IServiceCollection services, Action<IServiceCollection> register) => throw new NotImplementedException();
}
