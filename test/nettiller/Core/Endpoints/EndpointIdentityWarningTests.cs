// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental endpoint leases

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Tests of the warning about a host that is leased under two identities because no device key ties its protocols together.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EndpointIdentityWarningTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceEndpointRequest At(EndpointLeaseOpenerRig rig, int port, string host = "h.example.com", string? deviceKey = null)
	{
		DeviceEndpointRequest request = rig.Echo.Request(host);
		return request with { Target = request.Target with { Port = port, DeviceKey = deviceKey } };
	}

	private static List<CapturedLog> Warnings(EndpointLeaseOpenerRig rig) =>
		[.. rig.Logger.Entries.Where(static entry => entry.EventId.Id == NetTillerLogEvents.Lease.DEVICE_UNDER_TWO_IDENTITIES)];

	/// <summary>
	/// Verifies that a second identity of a host warns once, however many leases follow, and that the warning names the host and no credential.
	/// </summary>
	[Fact]
	public async Task TwoIdentitiesOfOneHost_WarnOnce()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		await using DeviceEndpointLease first = await rig.OpenAsync(At(rig, 22));

		// Act
		await using DeviceEndpointLease second = await rig.OpenAsync(At(rig, 830, "H.EXAMPLE.COM"));
		await using DeviceEndpointLease third = await rig.OpenAsync(At(rig, 443));

		// Assert
		CapturedLog warning = Assert.Single(Warnings(rig));
		Assert.Equal(LogLevel.Warning, warning.Level);
		Assert.Contains("H.EXAMPLE.COM", warning.Message, StringComparison.Ordinal);
		Assert.Contains("DeviceKey", warning.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(LoopbackEchoEndpoint.TOKEN, warning.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("830", warning.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the cases that say nothing: the same identity twice, another host, a device key on either lease, and a first lease that has ended.
	/// </summary>
	/// <param name="name">The case.</param>
	[Theory]
	[InlineData("same identity")]
	[InlineData("another host")]
	[InlineData("key on the first")]
	[InlineData("key on the second")]
	[InlineData("first one ended")]
	public async Task OtherCases_DoNotWarn(string name)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Pools.Capacity["echo"] = 2;
		DeviceEndpointLease first = await rig.OpenAsync(At(rig, 22, deviceKey: name == "key on the first" ? "router-1" : null));
		if (name == "first one ended")
		{
			await first.DisposeAsync();
		}

		// Act
		await using DeviceEndpointLease second = await rig.OpenAsync(At(
			rig,
			name == "same identity" ? 22 : 830,
			name == "another host" ? "i.example.com" : "h.example.com",
			name == "key on the second" ? "router-1" : null));

		// Assert
		Assert.Empty(Warnings(rig));
		await first.DisposeAsync();
	}

	/// <summary>
	/// Verifies that two openers that share what is remembered, as the credential domains of a process do, warn once between them.
	/// </summary>
	[Fact]
	public async Task TwoOpeners_SharingTheMemory_WarnOnce()
	{
		// Arrange
		await using EndpointLeaseOpenerRig one = new();
		await using EndpointLeaseOpenerRig two = new();
		two.Identities = one.Identities;
		await using DeviceEndpointLease first = await one.OpenAsync(At(one, 22));

		// Act
		await using DeviceEndpointLease second = await two.OpenAsync(At(two, 830));
		await using DeviceEndpointLease third = await one.OpenAsync(At(one, 443));

		// Assert
		Assert.Single(Warnings(two));
		Assert.Empty(Warnings(one));
	}

	/// <summary>
	/// Verifies that what is remembered stays within its bound: past it nothing is added and nothing more is warned, and an ended lease makes room.
	/// </summary>
	[Fact]
	public void TheMemory_IsBounded()
	{
		// Arrange
		EndpointIdentityTracker tracker = new(capacity: 2);
		CapturingLogger logger = new();
		Action first = tracker.Open("a", "a:1", logger);
		_ = tracker.Open("a", "a:1", logger);
		_ = tracker.Open("b", "b:1", logger);

		// Act: there is no room for another identity, so it is neither remembered nor compared.
		Action refused = tracker.Open("c", "c:1", logger);
		_ = tracker.Open("c", "c:2", logger);
		refused();

		// Assert
		Assert.Equal(2, tracker.Count);
		Assert.Empty(logger.Entries);

		first();
		Assert.Equal(2, tracker.Count);
	}

	/// <summary>
	/// Verifies that an identity is forgotten with its last lease, which makes room, and that the hosts that were warned about are bounded too.
	/// </summary>
	[Fact]
	public void TheMemory_ForgetsEndedLeases_AndWarnsAtMostItsBoundOfHosts()
	{
		// Arrange
		EndpointIdentityTracker tracker = new(capacity: 2);
		CapturingLogger logger = new();

		// Act: three hosts in turn, each under two identities at once, and none left open.
		foreach (string host in (string[])["a", "b", "c"])
		{
			Action first = tracker.Open(host, $"{host}:1", logger);
			Action second = tracker.Open(host, $"{host}:2", logger);
			first();
			second();
		}

		// Assert
		Assert.Equal(0, tracker.Count);
		Assert.Equal(2, logger.Entries.Count);
	}

	/// <summary>
	/// Verifies that without a logger a host is not used up: a later opener with a logger still warns about it.
	/// </summary>
	[Fact]
	public void WithoutALogger_TheHostIsStillWarnedAboutLater()
	{
		// Arrange
		EndpointIdentityTracker tracker = new();
		CapturingLogger logger = new();
		_ = tracker.Open("a", "a:1", null);
		_ = tracker.Open("a", "a:2", null);

		// Act
		_ = tracker.Open("a", "a:3", logger);

		// Assert
		Assert.Single(logger.Entries);
	}
}
