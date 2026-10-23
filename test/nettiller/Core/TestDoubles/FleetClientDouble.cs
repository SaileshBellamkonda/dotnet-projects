// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="INetTillerClient"/> for the tests of the fleet runner that need no device: <see cref="ExecuteAsync{T}"/> records the target and runs the operation with no session, and every other member is refused.
/// </summary>
/// <remarks>
/// The operation of a fleet test gets <see langword="null"/> as its session, because the runner passes the session on without looking at it. A refusal that <see cref="RefuseSynchronously"/> asks for is thrown by the call
/// itself, before a task is returned, as the real client does for a target that can never succeed.
/// </remarks>
internal sealed class FleetClientDouble : INetTillerClient
{
	private readonly Lock _gate = new();

	private readonly List<DeviceTarget> _calls = [];

	/// <summary>Gets or sets what to throw, synchronously, for a target; <see langword="null"/> from the function lets the call through.</summary>
	public Func<DeviceTarget, Exception?>? RefuseSynchronously { get; set; }

	/// <summary>Gets the targets of the calls, in the order the calls were made.</summary>
	public IReadOnlyList<DeviceTarget> Calls
	{
		get
		{
			lock (_gate)
			{
				return [.. _calls];
			}
		}
	}

	/// <inheritdoc/>
	public Task<T> ExecuteAsync<T>(DeviceTarget target, Func<DeviceSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(operation);

		if (RefuseSynchronously?.Invoke(target) is { } refusal)
		{
			throw refusal;
		}

		lock (_gate)
		{
			_calls.Add(target);
		}

		return operation(null!, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<CommandResult> SendCommandAsync(DeviceTarget target, string command, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<CommandResult>> SendCommandsAsync(DeviceTarget target, IReadOnlyList<string> commands, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ConfigResult> SendConfigAsync(DeviceTarget target, IReadOnlyList<string> commands, ConfigOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source, ConfigRetrievalOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<DeviceProbeResult> TestConnectionAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<FileTransferResult> TransferFileAsync(DeviceTarget target, FileTransferRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
