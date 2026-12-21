// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests read the resolved endpoint, which is experimental

using GoldBull.NetTiller.Core.Capabilities;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Tests of <see cref="DeviceOperationScope"/>: what the work of an operation is given.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The lease under test owns what is created for it and disposes it.")]
public sealed class DeviceOperationScopeTests
{
	/// <summary>
	/// Verifies that a scope hands out the operation and the endpoint of its lease, the connection and the facilities of the lease, and notes the first write.
	/// </summary>
	[Fact]
	public async Task Scope_HandsOutWhatTheLeaseHolds_AndNotesAWrite()
	{
		// Arrange
		ResolvedEndpoint endpoint = new("echo", "h.example.com", 7, "h.example.com:7", "h.example.com:7#echo", "linux", null, null);
		BoundedCloser closer = new(TimeSpan.FromSeconds(5), null, null, endpoint.Host, endpoint.Port, endpoint.DeviceType);
		LeaseCapabilities capabilities = new(new ListCapabilityRegistry(), endpoint.DeviceType, TransportDescriptor.ForSshLike(), InertDeviceTransport.Instance, closer);
		MemoryStream connection = new();
		await using DeviceEndpointLease lease = new(endpoint, new DeviceEndpointInfo(), connection, 1, capabilities, closer, static () => ValueTask.CompletedTask);
		DeviceOperationContext context = new(DeviceOperationKind.Management, endpoint.Host, endpoint.Port, endpoint.DeviceType, endpoint.Identity, null, null, "echo", 1, null) { IsDryRun = true };

		// Act
		DeviceOperationScope scope = new(context, lease, TimeProvider.System, NullLogger.Instance);
		bool before = scope.WriteSent;
		scope.NoteWriteSent();

		// Assert
		Assert.Same(context, scope.Context);
		Assert.Same(endpoint, scope.Endpoint);
		Assert.True(scope.IsDryRun);
		Assert.Same(TimeProvider.System, scope.TimeProvider);
		Assert.Same(NullLogger.Instance, scope.Logger);
		Assert.Same(connection, scope.Connection<MemoryStream>());
		Assert.Null(await scope.GetCapabilityAsync<object>(TestContext.Current.CancellationToken));
		Assert.False(before);
		Assert.True(scope.WriteSent);
	}
}
