// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Tests of <see cref="InertDeviceTransport"/>, the transport of an endpoint lease whose package opens its own connection.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InertDeviceTransportTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the transport is never alive, gives no text and no data, refuses a write and can be disposed any number of times.
	/// </summary>
	[Fact]
	public async Task InertTransport_ReadsNothingAndRefusesAWrite()
	{
		// Arrange
		InertDeviceTransport transport = InertDeviceTransport.Instance;

		// Act and Assert
		Assert.False(transport.IsAlive);
		Assert.Empty(transport.ReadAvailable());
		Assert.False(await transport.WaitForDataAsync(TimeSpan.FromHours(1), Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await transport.WriteAsync("x", Ct));
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.WaitForDataAsync(TimeSpan.Zero, new CancellationToken(canceled: true)));
		await transport.DisposeAsync();
		await transport.DisposeAsync();
	}
}
