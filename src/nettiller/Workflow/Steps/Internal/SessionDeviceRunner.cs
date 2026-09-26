// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// Runs multi-step flows over one device session opened through <see cref="INetTillerClient.ExecuteAsync{T}"/>.
/// </summary>
/// <remarks>
/// This layer is kept, as a seam and nothing more: the client's <see cref="INetTillerClient.ExecuteAsync{T}"/> is the engine, and the two small classes here (this one and
/// <see cref="SessionDeviceOperations"/>) only hide <see cref="DeviceSession"/> behind <see cref="IDeviceOperations"/> so that the flows which need one session for several steps can be tested without
/// a connection. It holds no policy, no retry, no logging and no failure handling; those belong to <see cref="NetTillerStepExecutor"/> and the client.
/// The client resolves credentials, takes a lease on the device (the per-device limit of open sessions), connects, and disposes the session when the
/// flow ends, so a whole flow (for example a guard check, a push, and its rollback) uses one connection and one lease.
/// <para>
/// The session is used exactly as <see cref="INetTillerClient.ExecuteAsync{T}"/> hands it over. The client already enters
/// privileged (enable) mode when an enable secret is configured, before it runs the operation, so nothing here enters
/// it again: the single-command steps and the multi-step steps behave alike.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated by the step registration factories, so it is not actually unused.")]
internal sealed class SessionDeviceRunner : IDeviceRunner
{
	private readonly INetTillerClient _client;

	/// <summary>
	/// Initializes a new instance of the <see cref="SessionDeviceRunner"/> class.
	/// </summary>
	/// <param name="client">The Core client.</param>
	public SessionDeviceRunner(INetTillerClient client)
	{
		ArgumentNullException.ThrowIfNull(client);
		_client = client;
	}

	/// <inheritdoc/>
	public Task<T> RunAsync<T>(DeviceTarget target, Func<IDeviceOperations, CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(operation);

		return _client.ExecuteAsync(
			target,
			(session, token) => operation(new SessionDeviceOperations(session), token),
			cancellationToken);
	}
}
