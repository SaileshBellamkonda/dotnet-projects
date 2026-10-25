// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// An <see cref="IDeviceRunner"/> test double that runs each operation as a separate call on a <see cref="FakeNetTillerClient"/>.
/// </summary>
/// <remarks>
/// The production runner opens a <see cref="DeviceSession"/> through <see cref="INetTillerClient.ExecuteAsync{T}"/>, which a fake
/// client cannot do; the flows under test only depend on <see cref="IDeviceOperations"/>.
/// </remarks>
internal sealed class ClientDeviceRunner(INetTillerClient client) : IDeviceRunner
{
	/// <inheritdoc/>
	public Task<T> RunAsync<T>(DeviceTarget target, Func<IDeviceOperations, CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
		=> operation(new Operations(client, target), cancellationToken);

	private sealed class Operations(INetTillerClient client, DeviceTarget target) : IDeviceOperations
	{
		// A session counts the lines it wrote; the fake client stands in for that count.
		public int ConfigLinesSent => client is FakeNetTillerClient fake ? fake.ConfigLinesSent : 0;

		// A session learns what the operation swallowed; the fake client records it so that a test can tell.
		public void NoteOperationFailure(Exception exception)
		{
			if (client is FakeNetTillerClient fake)
			{
				fake.NotedFailures.Add(exception);
			}
		}

		public Task<CommandResult> SendCommandAsync(string command, CommandOptions? options, CancellationToken cancellationToken)
			=> client.SendCommandAsync(target, command, options, cancellationToken);

		public Task<ConfigResult> SendConfigAsync(IReadOnlyList<string> commands, ConfigOptions? options, CancellationToken cancellationToken)
			=> client.SendConfigAsync(target, commands, options, cancellationToken);

	}
}
