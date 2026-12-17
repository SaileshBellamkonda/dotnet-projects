// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class SessionWriteGateTests
{
	/// <summary>A plugin filter that runs the call again when it ends with a failure of the library, up to a number of attempts, as a retry filter does, and that can do something between two attempts.</summary>
	/// <param name="attempts">The most attempts it makes, the first one included.</param>
	/// <param name="beforeRetry">What it does before each new attempt, or <see langword="null"/> for nothing.</param>
	private sealed class RetryingFilter(int attempts, Action? beforeRetry = null) : INetTillerOperationFilter
	{
		/// <summary>Gets the number of times the filter ran the call, the first attempt included.</summary>
		public int Attempts { get; private set; }

		/// <inheritdoc/>
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(context);
			ArgumentNullException.ThrowIfNull(continuation);

			while (true)
			{
				Attempts++;
				try
				{
					return await continuation(cancellationToken).ConfigureAwait(false);
				}
				catch (NetTillerException) when (Attempts < attempts)
				{
					beforeRetry?.Invoke();
				}
			}
		}
	}

	/// <summary>A client over a scripted device that can take a file, with the gate a test gives; the second connection of a platform that cannot carry the file channel on its shell is a second session.</summary>
	private sealed class TransferRig : IDisposable
	{
		private readonly ClientRig _rig;

		private readonly List<IosFileDevice> _ios = [];

		private readonly ManualTimeProvider _clock = new();

		internal TransferRig(string deviceType, ISessionWriteGate gate, Action<NetTillerOptions>? configure = null, IEnumerable<INetTillerOperationFilter>? filters = null, EventLog? events = null)
		{
			Linux = new LinuxFileDevice();
			Channel = new ScriptedFileTransferProvider { OnUploaded = OnUploaded };
			Sessions = new FakeDeviceSessionFactory(Open);
			_rig = new ClientRig(
				options =>
				{
					options.DeviceType = deviceType;
					options.Port = 22;
					options.MaxConcurrentSessionsPerDevice = 2;
					configure?.Invoke(options);
				},
				sessions: Sessions,
				time: _clock,
				filters: filters,
				eventLog: events,
				writeGate: gate,
				fileTransferProviders: [new FileChannels(Channel)]);
		}

		internal LinuxFileDevice Linux { get; }

		internal ScriptedFileTransferProvider Channel { get; }

		internal FakeDeviceSessionFactory Sessions { get; }

		internal RecordingLeaseCoordinator Leases => _rig.Leases;

		internal NetTillerClient Client => _rig.Client;

		public void Dispose() => _rig.Dispose();

		private ScriptedDeviceTransport Open(DeviceConnectionOptions options)
		{
			if (options.DeviceType != "cisco_ios")
			{
				return Linux.Attach(_clock);
			}

			IosFileDevice device = new();
			_ios.Add(device);
			return device.Attach(_clock);
		}

		private void OnUploaded(string remotePath, byte[] content)
		{
			if (_ios.Count > 0)
			{
				_ios[0].Files[remotePath["flash:/".Length..]] = content;
			}
			else
			{
				Linux.Receive(remotePath, content);
			}
		}
	}

	/// <summary>The file channels the client is given: one scripted channel.</summary>
	private sealed class FileChannels(ScriptedFileTransferProvider provider) : IDeviceCapabilityProvider<IFileTransferProvider>
	{
		/// <inheritdoc/>
		public ValueTask<IFileTransferProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<IFileTransferProvider?>(provider);
	}
}
