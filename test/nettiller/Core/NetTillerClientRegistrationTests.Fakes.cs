// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core;

public sealed partial class NetTillerClientRegistrationTests
{
	private sealed class ForwardingSessionFactory(IDeviceSessionFactory inner) : IDeviceSessionFactory
	{
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => inner.ConnectAsync(options, cancellationToken);
	}

	private sealed class CountingCoordinator : IDeviceLeaseCoordinator
	{
		private int _acquisitions;

		public int Acquisitions => Volatile.Read(ref _acquisitions);

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the lease and disposes it.")]
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _acquisitions);
			return ValueTask.FromResult(new DeviceLease(request.Key, 1, 1, static () => ValueTask.CompletedTask));
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class DefaultCredentialProvider : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<DeviceCredentials?>(new DeviceCredentials("provider-default-user", TestSessions.PASSWORD));
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class ProdCredentialProvider : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<DeviceCredentials?>(new DeviceCredentials("provider-prod-user", TestSessions.PASSWORD));
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class FirstFilter(EventLog events) : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			events.Add("first:before");
			return continuation(cancellationToken);
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class SecondFilter(EventLog events) : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			events.Add("second:before");
			return continuation(cancellationToken);
		}
	}
}
