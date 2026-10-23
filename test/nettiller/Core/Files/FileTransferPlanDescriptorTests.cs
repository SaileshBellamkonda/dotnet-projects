// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests that the pre-flight of a file transfer asks the descriptor of the session protocol whether it has a file channel, and not the name of the protocol: every case pairs a name with a descriptor that says the opposite.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileTransferPlanDescriptorTests
{
	private const string REFUSAL = "File transfer is not supported over the session protocol of this credential domain, which has no file channel. Select a protocol that carries one with the matching Use...Protocol verb.";

	private static readonly FileTransferRequest _request = new() { Direction = FileTransferDirection.Put, RemotePath = "/var/tmp/image.bin", Content = Encoding.ASCII.GetBytes("archive bytes") };

	private static FileTransferPlan Plan(TransportDescriptor descriptor)
	{
		ResolvedDevice device = new("device.example.com", 22, "linux", descriptor, null, "device.example.com:22");
		return FileTransferPlan.Create(_request, device, AllDrivers.Registry.Resolve("linux").Platform, AllDrivers.Registry, fileTransferRoot: null);
	}

	/// <summary>
	/// Verifies that a protocol without a file channel is refused with the fixed text, whatever its name is, before any credential is looked up.
	/// </summary>
	/// <param name="name">The name of the protocol.</param>
	[Theory]
	[InlineData("ssh")]
	[InlineData("acmeline")]
	public void Create_WhenTheDescriptorHasNoFileChannel_IsRefusedWithTheFixedText(string name)
	{
		// Arrange
		TransportDescriptor descriptor = TransportDescriptor.ForCustom(name) with { SupportsFileChannel = false };

		// Act
		DeviceUnsupportedException exception = Assert.Throws<DeviceUnsupportedException>(() => Plan(descriptor));

		// Assert
		Assert.Equal(REFUSAL, exception.Message);
	}

	/// <summary>
	/// Verifies that a protocol with a file channel is not refused by the plan, also when it is Telnet-like: the descriptor decides, and not the name of the protocol.
	/// </summary>
	[Fact]
	public void Create_WhenTheDescriptorDoesNotSayThereIsNoFileChannel_IsNotRefusedForATelnetLikeProtocol()
	{
		// Act
		FileTransferPlan plan = Plan(TransportDescriptor.ForTelnetLike() with { SupportsFileChannel = true });

		// Assert
		Assert.Equal("/var/tmp/image.bin", plan.Path);
	}

	/// <summary>
	/// Verifies that the refusal the core raises names neither a protocol nor the device type, the host or the remote path of the request.
	/// </summary>
	[Fact]
	public void Create_WhenTheDescriptorHasNoFileChannel_RefusesWithATextThatNamesNeitherAProtocolNorTheRequest()
	{
		// Arrange
		TransportDescriptor descriptor = TransportDescriptor.ForCustom("acmeline") with { SupportsFileChannel = false };

		// Act
		DeviceUnsupportedException exception = Assert.Throws<DeviceUnsupportedException>(() => Plan(descriptor));

		// Assert
		Assert.DoesNotContain("SSH", exception.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("Telnet", exception.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("acmeline", exception.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("linux", exception.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("device.example.com", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("/var/tmp/image.bin", exception.Message, StringComparison.Ordinal);
	}
}
