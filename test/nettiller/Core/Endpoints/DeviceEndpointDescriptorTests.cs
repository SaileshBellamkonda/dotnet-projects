// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental endpoint model

using System.Reflection;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Tests of <see cref="DeviceEndpointDescriptor"/> and of the types around it: the defaults, every problem that <see cref="DeviceEndpointDescriptor.Problems"/> reports, the fallback of the telemetry name and the experimental mark of the model.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceEndpointDescriptorTests
{
	private static DeviceEndpointDescriptor Plain(string key = "echo") => new() { Key = key, DefaultPort = 7 };

	/// <summary>
	/// Verifies the values of a descriptor that sets the two required members only.
	/// </summary>
	[Fact]
	public void Descriptor_WithRequiredMembersOnly_HasTheDefaults()
	{
		// Act
		DeviceEndpointDescriptor descriptor = Plain();

		// Assert
		Assert.Equal(EndpointCarrier.Own, descriptor.Carrier);
		Assert.Null(descriptor.CarrierService);
		Assert.Equal(EndpointNetworkTransport.Tcp, descriptor.NetworkTransport);
		Assert.False(descriptor.RequiresUsername);
		Assert.Equal(TransportSecretKinds.None, descriptor.AcceptedSecrets);
		Assert.Null(descriptor.LeaseGroup);
		Assert.Equal(1, descriptor.DefaultCapacity);
		Assert.False(descriptor.GuardEveryOperation);
		Assert.False(descriptor.SupportsDeviceDetection);
		Assert.False(descriptor.PayloadRedaction);
		Assert.Null(descriptor.TelemetryName);
		Assert.Equal("echo", descriptor.EffectiveTelemetryName);
		Assert.Empty(descriptor.DangerousOperations);
		Assert.Empty(descriptor.Problems());
	}

	/// <summary>
	/// Verifies that a set telemetry name replaces the key.
	/// </summary>
	[Fact]
	public void TelemetryName_WhenSet_IsUsedInPlaceOfTheKey()
	{
		// Act and Assert
		DeviceEndpointDescriptor named = new() { Key = "echo", DefaultPort = 7, TelemetryName = "loopback" };
		Assert.Equal("loopback", named.EffectiveTelemetryName);
		Assert.Empty(named.Problems());
	}

	/// <summary>
	/// Verifies that a descriptor that is valid in every member has no problem.
	/// </summary>
	[Fact]
	public void Problems_OfAChannelDescriptorInTheSessionGroup_IsEmpty()
	{
		// Arrange
		DeviceEndpointDescriptor descriptor = new()
		{
			Key = "echo-2",
			DefaultPort = 65535,
			Carrier = EndpointCarrier.Channel,
			CarrierService = "echo",
			LeaseGroup = EndpointLeaseGroups.Session,
			DangerousOperations = ["echo.system.*", new string('a', 64)],
		};

		// Act and Assert
		Assert.Empty(descriptor.Problems());
		Assert.Equal("session", EndpointLeaseGroups.Session);
	}

	/// <summary>
	/// Verifies that each member that breaks its rule is reported, by name.
	/// </summary>
	/// <param name="member">The member that the case breaks.</param>
	[Theory]
	[InlineData(nameof(DeviceEndpointDescriptor.Key))]
	[InlineData(nameof(DeviceEndpointDescriptor.DefaultPort))]
	[InlineData(nameof(DeviceEndpointDescriptor.DefaultCapacity))]
	[InlineData(nameof(DeviceEndpointDescriptor.Carrier))]
	[InlineData(nameof(DeviceEndpointDescriptor.CarrierService))]
	[InlineData(nameof(DeviceEndpointDescriptor.NetworkTransport))]
	[InlineData(nameof(DeviceEndpointDescriptor.LeaseGroup))]
	[InlineData(nameof(DeviceEndpointDescriptor.TelemetryName))]
	[InlineData(nameof(DeviceEndpointDescriptor.DangerousOperations))]
	public void Problems_OfABrokenMember_NamesTheMember(string member)
	{
		// Arrange
		DeviceEndpointDescriptor[] broken = member switch
		{
			nameof(DeviceEndpointDescriptor.Key) => [Plain("Echo"), Plain(""), Plain("e_cho"), Plain(new string('e', 33))],
			nameof(DeviceEndpointDescriptor.DefaultPort) => [new() { Key = "echo", DefaultPort = 0 }, new() { Key = "echo", DefaultPort = 65536 }],
			nameof(DeviceEndpointDescriptor.DefaultCapacity) => [new() { Key = "echo", DefaultPort = 7, DefaultCapacity = 0 }],
			nameof(DeviceEndpointDescriptor.Carrier) => [new() { Key = "echo", DefaultPort = 7, Carrier = (EndpointCarrier)2 }],
			nameof(DeviceEndpointDescriptor.CarrierService) =>
			[
				new() { Key = "echo", DefaultPort = 7, Carrier = EndpointCarrier.Channel },
				new() { Key = "echo", DefaultPort = 7, Carrier = EndpointCarrier.Channel, CarrierService = " " },
			],
			nameof(DeviceEndpointDescriptor.NetworkTransport) =>
			[
				new() { Key = "echo", DefaultPort = 7, NetworkTransport = (EndpointNetworkTransport)2 },
				new() { Key = "echo", DefaultPort = 7, Carrier = EndpointCarrier.Channel, CarrierService = "echo", NetworkTransport = EndpointNetworkTransport.Udp },
			],
			nameof(DeviceEndpointDescriptor.LeaseGroup) => [new() { Key = "echo", DefaultPort = 7, LeaseGroup = "Session" }, new() { Key = "echo", DefaultPort = 7, LeaseGroup = "a#b" }],
			nameof(DeviceEndpointDescriptor.TelemetryName) => [new() { Key = "echo", DefaultPort = 7, TelemetryName = "Echo_1" }],
			_ =>
			[
				new() { Key = "echo", DefaultPort = 7, DangerousOperations = [" "] },
				new() { Key = "echo", DefaultPort = 7, DangerousOperations = [new string('a', 65)] },
				new() { Key = "echo", DefaultPort = 7, DangerousOperations = [null!] },
			],
		};

		// Act and Assert
		Assert.All(broken, descriptor => Assert.StartsWith(member, Assert.Single(descriptor.Problems()), StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the list of dangerous operations is a copy, so a later change of the source does not change the descriptor.
	/// </summary>
	[Fact]
	public void DangerousOperations_AfterTheSourceChanges_KeepsTheFirstEntries()
	{
		// Arrange
		List<string> source = ["echo.stop"];
		DeviceEndpointDescriptor descriptor = new() { Key = "echo", DefaultPort = 7, DangerousOperations = source };

		// Act
		source.Clear();

		// Assert
		Assert.Equal(["echo.stop"], descriptor.DangerousOperations);
		_ = Assert.Throws<ArgumentNullException>(() => new DeviceEndpointDescriptor { Key = "echo", DefaultPort = 7, DangerousOperations = null! });
	}

	/// <summary>
	/// Verifies that the numbers of the enumerations of the model are fixed.
	/// </summary>
	[Fact]
	public void TheEnumerationsOfTheModel_HaveTheFixedValues()
	{
		// Act and Assert
		Assert.Equal([(EndpointCarrier.Own, 0), (EndpointCarrier.Channel, 1)], Enum.GetValues<EndpointCarrier>().Select(static value => (value, (int)value)));
		Assert.Equal([(EndpointNetworkTransport.Tcp, 0), (EndpointNetworkTransport.Udp, 1)], Enum.GetValues<EndpointNetworkTransport>().Select(static value => (value, (int)value)));
		Assert.Equal(
			[(TransportSecretKinds.None, 0), (TransportSecretKinds.Password, 1), (TransportSecretKinds.PrivateKey, 2), (TransportSecretKinds.Token, 4), (TransportSecretKinds.ClientCertificate, 8)],
			Enum.GetValues<TransportSecretKinds>().Select(static value => (value, (int)value)));
	}

	/// <summary>
	/// Verifies that the new types and the appended members of the stable enumerations carry the experimental mark of the endpoint model.
	/// </summary>
	[Fact]
	public void TheEndpointModel_IsMarkedExperimental()
	{
		// Arrange
		MemberInfo[] marked =
		[
			typeof(DeviceEndpointDescriptor),
			typeof(EndpointCarrier),
			typeof(EndpointNetworkTransport),
			typeof(EndpointLeaseGroups),
			typeof(ResolvedEndpoint),
			typeof(ConnectionPurpose).GetField(nameof(ConnectionPurpose.Endpoint))!,
			typeof(TransportSecretKinds).GetField(nameof(TransportSecretKinds.Token))!,
			typeof(TransportSecretKinds).GetField(nameof(TransportSecretKinds.ClientCertificate))!,
		];

		// Act and Assert
		Assert.All(marked, member => Assert.Equal("GBNP0003", member.GetCustomAttribute<ExperimentalAttribute>()?.DiagnosticId));
	}
}
