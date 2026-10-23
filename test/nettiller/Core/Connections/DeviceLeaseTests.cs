// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="DeviceLease"/> and <see cref="DeviceLeaseRequest"/>: the value types of the lease contract.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceLeaseTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	#region DeviceLease

	/// <summary>
	/// Verifies that the lease reports what it was created with.
	/// </summary>
	[Fact]
	public async Task Constructor_KeepsTheValuesItWasGiven()
	{
		// Arrange
		using CancellationTokenSource lost = new();

		// Act
		await using DeviceLease lease = new("sw01:22", 2, 41, static () => ValueTask.CompletedTask, lost.Token);

		// Assert
		Assert.Equal("sw01:22", lease.Key);
		Assert.Equal(2, lease.Slots);
		Assert.Equal(41, lease.FenceToken);
		Assert.Equal(lost.Token, lease.LostToken);
	}

	/// <summary>
	/// Verifies that the lease refuses a missing key, a missing release callback and fewer than one slot.
	/// </summary>
	[Fact]
	public void Constructor_WithInvalidArguments_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => new DeviceLease(null!, 1, 1, static () => ValueTask.CompletedTask));
		_ = Assert.Throws<ArgumentException>(static () => new DeviceLease(" ", 1, 1, static () => ValueTask.CompletedTask));
		_ = Assert.Throws<ArgumentOutOfRangeException>(static () => new DeviceLease("k", 0, 1, static () => ValueTask.CompletedTask));
		_ = Assert.Throws<ArgumentNullException>(static () => new DeviceLease("k", 1, 1, null!));
	}

	/// <summary>
	/// Verifies that disposing releases once, however often and from however many threads it is called.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_RunsTheReleaseExactlyOnce()
	{
		// Arrange
		int releases = 0;
		DeviceLease lease = new("k", 1, 1, () =>
		{
			_ = Interlocked.Increment(ref releases);
			return ValueTask.CompletedTask;
		});

		// Act
		await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(async () => await lease.DisposeAsync(), Ct)));
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(1, releases);
	}

	/// <summary>
	/// Verifies that a failure of the release is reported to the first disposer only, and that a later dispose does not run the release again.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheReleaseFails_ReportsItOnceAndDoesNotRetry()
	{
		// Arrange
		int releases = 0;
		DeviceLease lease = new("k", 1, 1, () =>
		{
			releases++;
			return ValueTask.FromException(new InvalidOperationException("store gone"));
		});

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(async () => await lease.DisposeAsync());
		await lease.DisposeAsync();

		// Assert
		Assert.Equal("store gone", failure.Message);
		Assert.Equal(1, releases);
	}

	#endregion

	#region DeviceLeaseRequest

	/// <summary>
	/// Verifies the defaults of a request and that a request with a key and a capacity is valid.
	/// </summary>
	[Fact]
	public void Request_WithKeyAndCapacity_HasTheDefaultsAndIsValid()
	{
		// Act
		DeviceLeaseRequest request = new() { Key = "sw01:22", Capacity = 1 };

		// Assert
		Assert.Equal(1, request.Slots);
		Assert.Equal(TimeSpan.FromSeconds(30), request.WaitTimeout);
		Assert.Equal(TimeSpan.FromMinutes(5), request.Ttl);
		Assert.Equal(DeviceLeaseFailurePolicy.FailClosed, request.FailurePolicy);
		Assert.Empty(request.Validate());
	}

	/// <summary>
	/// Verifies that the accepted limits are accepted: an infinite and a zero wait, and a key of the longest length.
	/// </summary>
	[Fact]
	public void Request_WithTheLimitsOfTheRange_IsValid()
	{
		// Act and Assert
		Assert.Empty((new DeviceLeaseRequest { Key = "k", Capacity = 1, WaitTimeout = Timeout.InfiniteTimeSpan }).Validate());
		Assert.Empty((new DeviceLeaseRequest { Key = "k", Capacity = 1, WaitTimeout = TimeSpan.Zero }).Validate());
		Assert.Empty((new DeviceLeaseRequest { Key = new string('k', 512), Capacity = 1 }).Validate());
	}

	/// <summary>
	/// Verifies each problem of a request on its own, and that the message names the member and never the value.
	/// </summary>
	/// <param name="member">The member that is wrong.</param>
	[Theory]
	[InlineData("Key")]
	[InlineData("LongKey")]
	[InlineData("Slots")]
	[InlineData("Capacity")]
	[InlineData("WaitTimeout")]
	[InlineData("Ttl")]
	[InlineData("FailurePolicy")]
	public void Request_WithOneInvalidMember_ReportsThatMember(string member)
	{
		// Arrange
		DeviceLeaseRequest valid = new() { Key = "secret-device-key", Capacity = 1 };
		DeviceLeaseRequest request = member switch
		{
			"Key" => valid with { Key = "" },
			"LongKey" => valid with { Key = new string('x', 513) },
			"Slots" => valid with { Slots = 0 },
			"Capacity" => valid with { Capacity = -1 },
			"WaitTimeout" => valid with { WaitTimeout = TimeSpan.FromMilliseconds(-2) },
			"Ttl" => valid with { Ttl = TimeSpan.Zero },
			_ => valid with { FailurePolicy = (DeviceLeaseFailurePolicy)9 },
		};

		// Act
		IReadOnlyList<string> problems = request.Validate();

		// Assert
		string problem = Assert.Single(problems);
		Assert.StartsWith(member == "LongKey" ? "Key" : member, problem, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-device-key", problem, StringComparison.Ordinal);
	}

	#endregion
}
