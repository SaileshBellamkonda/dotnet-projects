// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// What the activities that a package contributes are created with: the client of their credential domain, the runner that runs them, and the services of the container.
/// </summary>
/// <remarks>
/// <para>
/// A context is made each time the container resolves the activities of a registration (see <see cref="ContributedActivitiesDurableTaskWorkerBuilderExtensions.AddContributedActivities"/>) and is passed to the delegate that creates them. It
/// holds the options and the secrets that were read at that moment, so a package must not keep a context, or the runner it holds, beyond the activity instance that it created.
/// </para>
/// </remarks>
/// <seealso cref="DeviceActivityRunner"/>
public sealed class DeviceActivityContext
{
	internal DeviceActivityContext(INetTillerClient client, DeviceActivityRunner runner, IServiceProvider services, string? serviceKey)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(services);

		Client = client;
		Runner = runner;
		Services = services;
		ServiceKey = serviceKey;
	}

	/// <summary>
	/// Gets the client of the credential domain.
	/// </summary>
	/// <value>The <see cref="INetTillerClient"/> registered for <see cref="ServiceKey"/>, which opens the sessions to the devices of the domain.</value>
	public INetTillerClient Client { get; }

	/// <summary>
	/// Gets the runner of the registration.
	/// </summary>
	/// <value>The runner that runs the activities with the deadline, the failure mapping and the scrubbing of NetTiller.</value>
	public DeviceActivityRunner Runner { get; }

	/// <summary>
	/// Gets the services of the container.
	/// </summary>
	/// <value>The provider that resolved the activities, for the services that a package needs besides the client.</value>
	public IServiceProvider Services { get; }

	/// <summary>
	/// Gets the service key of the credential domain.
	/// </summary>
	/// <value>The service key of the registration, which prefixes the names of its activities; <see langword="null"/> for the default domain.</value>
	public string? ServiceKey { get; }
}
