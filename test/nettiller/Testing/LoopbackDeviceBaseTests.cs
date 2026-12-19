// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of <see cref="LoopbackDeviceBase"/>: what a test device saw is counted, so that "nothing was sent" is an assertion.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LoopbackDeviceBaseTests
{
	private sealed class Probe : LoopbackDeviceBase
	{
		public void Connect() => NoteConnection();

		public void Receive(string request) => NoteRequest(request);
	}

	/// <summary>
	/// Verifies that a new device saw nothing, and that concurrent requests are all counted with their length in UTF-8.
	/// </summary>
	[Fact]
	public async Task Counters_UnderConcurrency_CountEveryRequestAndByte()
	{
		// Arrange
		Probe device = new();
		Assert.Equal((0L, 0, 0), (device.BytesReceived, device.RequestsSeen, device.ConnectionsOpened));

		// Act
		await Task.WhenAll(Enumerable.Range(0, 100).Select(_ => Task.Run(() =>
		{
			device.Connect();
			device.Receive("né");
		}, TestContext.Current.CancellationToken)));

		// Assert
		Assert.Equal((100L * Encoding.UTF8.GetByteCount("né"), 100, 100), (device.BytesReceived, device.RequestsSeen, device.ConnectionsOpened));
		Assert.Equal(Enumerable.Repeat("né", 100), device.Requests);
		_ = Assert.Throws<ArgumentNullException>(() => device.Receive(null!));
	}
}
