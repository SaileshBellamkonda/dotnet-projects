// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The client that the connection guard scenarios run the guard in: a real container built with <c>AddNetTiller</c>, a scripted device behind the SSH-like protocol, a lease coordinator that counts, the fake clock of the
/// harness, and the guards of the scenario registered through <c>AddConnectionGuard</c>.
/// </summary>
/// <remarks>
/// <para>
/// Nothing in it is a double of the client: the chain of guards, the lease, the fingerprint of the credentials and the loop of the connect retry are the ones of production, and only the device, the lease coordinator and, when a
/// scenario asks for repeats, the connect retry policy are scripted. The
/// credentials are fixed texts that no failure message may contain, so a scenario can look for them.
/// </para>
/// </remarks>
internal sealed class ConnectionGuardContractRig : IAsyncDisposable
{
	/// <summary>The user name of the client; no refusal text may contain it.</summary>
	internal const string USER_NAME = "contract-operator";

	/// <summary>The password of the client; no refusal text may contain it.</summary>
	internal const string PASSWORD = "contract-password-4f8a1c";

	/// <summary>The command of a call that connects, which the scripted Linux device answers.</summary>
	internal const string COMMAND = "uname -r";

	/// <summary>What the scripted Linux device answers to <see cref="COMMAND"/>.</summary>
	internal const string COMMAND_OUTPUT = "6.8.0-generic";

	private const string OWNER = "GoldBull.NetTiller.TestKit";

	private readonly ServiceProvider _provider;

	private ConnectionGuardContractRig(ServiceProvider provider, ConnectionGuardContractTransportFactory transports, ConnectionGuardContractLeaseCoordinator leases)
	{
		_provider = provider;
		Transports = transports;
		Leases = leases;
		Client = provider.GetRequiredService<INetTillerClient>();
	}

	/// <summary>Gets the transport factory behind the client.</summary>
	/// <value>The factory, which records every connect.</value>
	internal ConnectionGuardContractTransportFactory Transports { get; }

	/// <summary>Gets the lease coordinator behind the client.</summary>
	/// <value>The coordinator, which counts the leases it granted and the leases that were released.</value>
	internal ConnectionGuardContractLeaseCoordinator Leases { get; }

	/// <summary>Gets the client the scenarios call.</summary>
	/// <value>The client of the container.</value>
	internal INetTillerClient Client { get; }

	/// <summary>Creates the client for a scenario.</summary>
	/// <param name="clock">The clock of the harness.</param>
	/// <param name="guards">The guards to register, in registration order; the container identifies a guard by its type, so each has a type of its own.</param>
	/// <param name="configure">Changes the options of the client, or <see langword="null"/> to keep a Linux device and no session pool.</param>
	/// <param name="retryPolicy">The connect retry policy of the client, registered as the policy of the credential domain, or <see langword="null"/> to keep the policy of the core, which makes one attempt per connect.</param>
	/// <returns>The rig; the caller disposes it.</returns>
	internal static ConnectionGuardContractRig Create(ManualTimeProvider clock, IEnumerable<IConnectionGuard> guards, Action<NetTillerOptions>? configure = null, IConnectRetryPolicy? retryPolicy = null)
	{
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(guards);

		ConnectionGuardContractTransportFactory transports = new(clock);
		ConnectionGuardContractLeaseCoordinator leases = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(clock);
		if (retryPolicy is not null)
		{
			// A policy that is registered before AddNetTiller is kept: the core adds its own policy of one attempt only when the container has none.
			_ = services.AddSingleton(retryPolicy);
		}

		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(options =>
		{
			options.DeviceType = "linux";
			options.Username = USER_NAME;
			options.Password = PASSWORD;
			configure?.Invoke(options);
		});
		_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), transports);
		_ = builder.UseLeaseCoordinator(leases);
		_ = builder.ConfigureGovernance(governance =>
		{
			foreach (IConnectionGuard guard in guards)
			{
				_ = governance.AddConnectionGuard(guard);
			}
		});

		return new ConnectionGuardContractRig(services.BuildServiceProvider(), transports, leases);
	}

	/// <summary>Makes a call that connects to a device and runs one command.</summary>
	/// <param name="device">The host of the device.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the command, or the exception that ended the call (a refusal by a guard, a failure to connect, or a cancellation); exactly one of the two is <see langword="null"/>.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The call exists to capture whatever ends it, so that a scenario can judge it.")]
	internal async Task<(CommandResult? Result, Exception? Failure)> CallAsync(string device, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(device);

		try
		{
			return (await Client.SendCommandAsync(new DeviceTarget(device), COMMAND, cancellationToken: cancellationToken).ConfigureAwait(false), null);
		}
		catch (Exception ex)
		{
			return (null, ex);
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _provider.DisposeAsync();
}
