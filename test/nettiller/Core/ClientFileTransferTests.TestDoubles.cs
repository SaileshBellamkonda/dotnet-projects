// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.NetTiller.Core.Telemetry;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

public sealed partial class ClientFileTransferTests
{
	/// <summary>The file channel provider the client is given: it returns one scripted channel and remembers which transport it was asked about.</summary>
	private sealed class FakeFileChannels(ScriptedFileTransferProvider provider) : IDeviceCapabilityProvider<IFileTransferProvider>
	{
		internal List<IDeviceTransport> Asked { get; } = [];

		public ValueTask<IFileTransferProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(context);

			Asked.Add(context.DeviceTransport);
			return ValueTask.FromResult<IFileTransferProvider?>(provider);
		}
	}

	/// <summary>A session write gate that denies every request and records it.</summary>
	private sealed class DenyingGate : ISessionWriteGate
	{
		/// <summary>Gets the requests the gate was asked about, in order.</summary>
		public List<WriteGateRequest> Requests { get; } = [];

		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			Requests.Add(request);
			return ValueTask.FromResult(CommandPolicyDecision.Deny("gate.readonly"));
		}
	}

	private sealed class Rig : IDisposable
	{
		private readonly TelemetryMeterFactory _meters = new();

		private readonly List<IosFileDevice> _ios = [];

		internal Rig(Action<NetTillerOptions>? configure, ILogger? logger, bool withChannel, IEnumerable<INetTillerOperationFilter>? filters, bool fileConnections, ISessionWriteGate? writeGate = null)
		{
			Time = new ManualTimeProvider();
			Options = new NetTillerOptions
			{
				DeviceType = "linux",
				Username = "netops",
				Password = TestSessions.PASSWORD,
				Port = 22,
				MaxConcurrentSessionsPerDevice = 1,
				SessionAcquireTimeout = TimeSpan.Zero,
			};
			configure?.Invoke(Options);

			Linux = new LinuxFileDevice();
			Channel = new ScriptedFileTransferProvider { OnUploaded = OnUploaded };
			Providers = new FakeFileChannels(Channel);
			Sessions = new RecordingSessions(Open);
			Leases = new RecordingLeaseCoordinator(new InProcessDeviceLeaseCoordinator(Time));
			Client = new NetTillerClient(
				Options,
				serviceKey: null,
				AllDrivers.Registry,
				fileConnections ? Sessions : new SessionsWithoutFileConnections(Sessions),
				Leases,
				new IdleSessionRegistry(),
				new NetTillerTelemetry(_meters, Time),
				Time,
				new SignatureDeviceTypeDetector(AllDrivers.Registry, Time),
				HostNormalizer.Instance,
				SingleAttemptConnectRetryPolicy.Instance,
				filters,
				logger,
				outputParser: null,
				credentialProvider: null,
				fileTransferProviders: withChannel ? [Providers] : [],
				transport: TransportDescriptor.ForSshLike(),
				writeGate: writeGate);
		}

		internal ManualTimeProvider Time { get; }

		internal NetTillerOptions Options { get; }

		internal LinuxFileDevice Linux { get; }

		internal List<IosFileDevice> Ios => _ios;

		internal ScriptedFileTransferProvider Channel { get; }

		internal FakeFileChannels Providers { get; }

		internal RecordingSessions Sessions { get; }

		internal RecordingLeaseCoordinator Leases { get; }

		internal NetTillerClient Client { get; }

		/// <summary>Makes the copy wait until the returned source is completed, so a test can look at the slots while the transfer holds them.</summary>
		internal (Task Reached, TaskCompletionSource Release) BlockTheCopy()
		{
			TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
			TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
			Channel.BeforeTransfer = async token =>
			{
				_ = reached.TrySetResult();
				await release.Task.WaitAsync(token);
			};
			return (reached.Task, release);
		}

		public void Dispose() => _meters.Dispose();

		private ScriptedDeviceTransport Open(DeviceConnectionOptions options)
		{
			if (options.DeviceType != "cisco_ios")
			{
				return Linux.Attach(Time);
			}

			IosFileDevice device = new();
			_ios.Add(device);
			return device.Attach(Time);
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

	/// <summary>The scripted session factory, able to open the connection of a file channel without a shell like the default factory does.</summary>
	private sealed class RecordingSessions(Func<DeviceConnectionOptions, ScriptedDeviceTransport> open) : IDeviceSessionFactory, IDeviceFileConnectionFactory
	{
		private readonly FakeDeviceSessionFactory _inner = new(open);

		private readonly List<DeviceConnectionOptions> _fileConnections = [];

		private readonly List<FileOnlyTransport> _fileTransports = [];

		private Exception? _fileFailure;

		internal IReadOnlyList<DeviceConnectionOptions> Connections => _inner.Connections;

		internal IReadOnlyList<ScriptedDeviceTransport> Transports => _inner.Transports;

		internal List<DeviceConnectionOptions> FileConnections => _fileConnections;

		internal IReadOnlyList<FileOnlyTransport> FileTransports => _fileTransports;

		internal void FailFileConnection(Exception failure) => _fileFailure = failure;

		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => _inner.ConnectAsync(options, cancellationToken);

		public Task<DeviceFileConnection> ConnectFileChannelAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			_fileConnections.Add(options);
			if (_fileFailure is not null)
			{
				throw _fileFailure;
			}

			FileOnlyTransport transport = new();
			_fileTransports.Add(transport);
			return Task.FromResult(DeviceFileConnection.ForTransport(transport, options, TransportDescriptor.ForSshLike()));
		}
	}

	/// <summary>A session factory that cannot open a connection without a shell: only the sessions of the wrapped factory.</summary>
	private sealed class SessionsWithoutFileConnections(IDeviceSessionFactory inner) : IDeviceSessionFactory
	{
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => inner.ConnectAsync(options, cancellationToken);
	}

	/// <summary>The transport of a connection that has no shell: nothing to read, nothing to write.</summary>
	private sealed class FileOnlyTransport : IDeviceTransport
	{
		public bool Disposed { get; private set; }

		public bool IsAlive => !Disposed;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => throw new InvalidOperationException("A connection without a shell has nothing to write to.");

		public string ReadAvailable() => string.Empty;

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync()
		{
			Disposed = true;
			return ValueTask.CompletedTask;
		}
	}
}
