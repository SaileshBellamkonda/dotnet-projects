// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Files;

using static GoldBull.NetTiller.Protocol.Ssh.ScpScript;

namespace GoldBull.NetTiller.Protocol.Ssh;

public sealed partial class ScpFileTransferTests
{
	private sealed class Rig : IAsyncDisposable
	{
		private readonly CarrierServer _server;

		private Rig(CarrierServer server, ScpScript script, SshShellTransport transport)
		{
			_server = server;
			Script = script;
			Transport = transport;
			Provider = new ScpFileTransferProvider(transport.Channels, TimeProvider.System);
		}

		internal ScpScript Script { get; }

		internal CarrierServer Server => _server;

		internal SshShellTransport Transport { get; }

		internal ScpFileTransferProvider Provider { get; }

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The rig owns the server and disposes it; a failed connect disposes it here.")]
		internal static async Task<Rig> StartAsync(CancellationToken cancellationToken, ScpFault fault = ScpFault.None, Action<SshOptions>? configure = null)
		{
			ScpScript script = new() { Fault = fault };
			CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ExecHandler = script.Handle }, cancellationToken: cancellationToken);
			try
			{
				SshShellTransport transport = await SshHarness.ConnectAsync(server, cancellationToken, configure);
				return new Rig(server, script, transport);
			}
			catch
			{
				await server.DisposeAsync();
				throw;
			}
		}

		internal static async Task WaitUntilAsync(Func<bool> condition)
		{
			using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
			deadline.CancelAfter(TimeSpan.FromSeconds(10));
			while (!condition())
			{
				await Task.Delay(TimeSpan.FromMilliseconds(10), deadline.Token);
			}
		}

		/// <summary>Waits (a second at most) until the server has seen the client close every exec channel it opened.</summary>
		internal async Task AssertNoChannelStaysOpenAsync()
		{
			using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
			deadline.CancelAfter(TimeSpan.FromSeconds(1));
			try
			{
				while (Script.OpenChannels > 0)
				{
					await Task.Delay(TimeSpan.FromMilliseconds(10), deadline.Token);
				}
			}
			catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
			{
				Assert.Fail($"{Script.OpenChannels} exec channel(s) stayed open on the device.");
			}
		}

		public async ValueTask DisposeAsync()
		{
			await Transport.DisposeAsync();
			await _server.DisposeAsync();
		}
	}

	/// <summary>A stream whose reported length, readability and failures a test sets.</summary>
	private sealed class StubStream(byte[] content) : Stream
	{
		private readonly MemoryStream _inner = new(content);

		internal long? ReportedLength { get; set; } = content.Length;

		internal bool Readable { get; set; } = true;

		internal Exception? ReadFailure { get; set; }

		internal Exception? WriteFailure { get; set; }

		public override bool CanRead => Readable;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => ReportedLength ?? throw new NotSupportedException();

		public override long Position
		{
			get => ReportedLength is null ? throw new NotSupportedException() : _inner.Position;
			set => throw new NotSupportedException();
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			ReadFailure is not null ? throw ReadFailure : _inner.ReadAsync(buffer, cancellationToken);

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
			WriteFailure is not null ? throw WriteFailure : ValueTask.CompletedTask;

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_inner.Dispose();
			}

			base.Dispose(disposing);
		}
	}

	private sealed class NoExecChannels : ISshChannelProvider
	{
		public SshChannelCapabilities Capabilities { get; } = new() { SupportsExec = false };

		public ValueTask<ISshChannel> OpenExecAsync(string command, SshChannelOptions? options = null, CancellationToken cancellationToken = default) => throw new InvalidOperationException();

		public ValueTask<ISshChannel> OpenDirectTcpIpAsync(string host, int port, SshChannelOptions? options = null, CancellationToken cancellationToken = default) => throw new InvalidOperationException();
	}

	private sealed class ForeignTransport : IDeviceTransport
	{
		public bool IsAlive => true;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public string ReadAvailable() => string.Empty;

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class TransportContext(IDeviceTransport transport) : DeviceCapabilityContext
	{
		public override string DeviceType => "linux";

		public override TransportDescriptor Transport { get; } = TransportDescriptor.ForSshLike();

		public override IDeviceTransport DeviceTransport => transport;

		public override ValueTask<TCapability?> GetCapabilityAsync<TCapability>(CancellationToken cancellationToken = default)
			where TCapability : class => ValueTask.FromResult<TCapability?>(null);
	}
}
