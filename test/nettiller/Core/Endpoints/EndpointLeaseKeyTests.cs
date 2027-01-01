// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests name the experimental lease groups

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Tests of <see cref="EndpointLeaseKey"/>: which pool an endpoint counts in, the lease key of each pool and its capacity.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EndpointLeaseKeyTests
{
	private static DeviceEndpointDescriptor Descriptor(string? leaseGroup = null) => new() { Key = "echo", DefaultPort = 7, LeaseGroup = leaseGroup, DefaultCapacity = 3 };

	/// <summary>
	/// Verifies that the group of a request wins over the group of the descriptor, and that the key of the protocol is the group when neither is set.
	/// </summary>
	[Fact]
	public void GroupOf_TakesTheRequestThenTheDescriptorThenTheKey()
	{
		// Act and Assert
		Assert.Equal("echo", EndpointLeaseKey.GroupOf(null, Descriptor()));
		Assert.Equal("shared", EndpointLeaseKey.GroupOf(null, Descriptor("shared")));
		Assert.Equal("stream", EndpointLeaseKey.GroupOf("stream", Descriptor("shared")));
	}

	/// <summary>
	/// Verifies that the session pool is keyed by the identity alone, and every other pool by the identity and the group.
	/// </summary>
	[Fact]
	public void Compose_KeysTheSessionPoolByTheIdentity_AndAnotherPoolByIdentityAndGroup()
	{
		// Act and Assert
		Assert.Equal("h.example.com:7", EndpointLeaseKey.Compose("h.example.com:7", EndpointLeaseGroups.Session));
		Assert.Equal("h.example.com:7#echo", EndpointLeaseKey.Compose("h.example.com:7", "echo"));
	}

	/// <summary>
	/// Verifies that a key of the longest length a lease accepts stays as it is, and that a longer one is shortened to a stable text that still tells keys apart.
	/// </summary>
	[Fact]
	public void Compose_ShortensAKeyThatIsTooLong_AndKeepsKeysApart()
	{
		// Arrange
		string fits = new string('d', 507);
		string over = new string('d', 508);

		// Act
		string whole = EndpointLeaseKey.Compose(fits, "echo");
		string hashed = EndpointLeaseKey.Compose(over, "echo");

		// Assert
		Assert.Equal(512, whole.Length);
		Assert.Equal(fits + "#echo", whole);
		string full = over + "#echo";
		Assert.Equal(full[..440] + "~" + Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(full))), hashed);
		Assert.Equal(484, hashed.Length);
		Assert.Equal(hashed, EndpointLeaseKey.Compose(over, "echo"));
		Assert.NotEqual(hashed, EndpointLeaseKey.Compose(over, "ping"));
		Assert.NotEqual(hashed, EndpointLeaseKey.Compose(over + "d", "echo"));
	}

	/// <summary>
	/// Verifies that the cut does not split a character of two code units, which a store of text could not keep.
	/// </summary>
	[Fact]
	public void Compose_DoesNotCutThroughACharacterOfTwoCodeUnits()
	{
		// Arrange
		string identity = new string('d', 439) + "\U0001F600" + new string('d', 100);

		// Act
		string key = EndpointLeaseKey.Compose(identity, "echo");

		// Assert
		Assert.Equal(new string('d', 439) + "~", key[..440]);
		Assert.Equal(483, key.Length);
	}

	/// <summary>
	/// Verifies that a pool takes the capacity set for its group before the one set for its protocol, and that the session pool takes neither.
	/// </summary>
	[Fact]
	public void CapacityOf_ReadsTheCapacityOfTheGroupFirst()
	{
		// Arrange
		NetTillerOptions options = new() { MaxConcurrentSessionsPerDevice = 2 };
		EndpointPoolOptions pools = new();
		pools.Capacity["echo"] = 5;
		pools.Capacity["Stream"] = 7;
		pools.Capacity[EndpointLeaseGroups.Session] = 9;

		// Act and Assert
		Assert.Equal(7, EndpointLeaseKey.CapacityOf(options, pools, Descriptor(), "stream"));
		Assert.Equal(5, EndpointLeaseKey.CapacityOf(options, pools, Descriptor(), "echo"));
		Assert.Equal(5, EndpointLeaseKey.CapacityOf(options, pools, Descriptor(), "other"));
		Assert.Equal(2, EndpointLeaseKey.CapacityOf(options, pools, Descriptor(), EndpointLeaseGroups.Session));
	}

	/// <summary>
	/// Verifies that the session pool keeps the session cap, and that another pool takes the capacity set for the protocol, else the one of its descriptor.
	/// </summary>
	[Fact]
	public void CapacityOf_ReadsTheSessionCapOrTheCapacityOfTheProtocol()
	{
		// Arrange
		NetTillerOptions options = new() { MaxConcurrentSessionsPerDevice = 2 };
		EndpointPoolOptions pools = new();

		// Act and Assert
		Assert.Equal(2, EndpointLeaseKey.CapacityOf(options, pools, Descriptor(), EndpointLeaseGroups.Session));
		Assert.Equal(3, EndpointLeaseKey.CapacityOf(options, pools, Descriptor(), "echo"));
		pools.Capacity["ECHO"] = 5;
		Assert.Equal(5, EndpointLeaseKey.CapacityOf(options, pools, Descriptor(), "echo"));
		Assert.Equal(5, EndpointLeaseKey.CapacityOf(options, pools, Descriptor(), "stream"));
		Assert.Equal(2, EndpointLeaseKey.CapacityOf(options, pools, Descriptor(), EndpointLeaseGroups.Session));
	}
}
