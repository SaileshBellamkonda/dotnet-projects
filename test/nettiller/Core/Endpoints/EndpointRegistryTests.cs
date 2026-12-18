// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental endpoint model

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>Tests of <see cref="DeviceEndpointRegistry"/>, the list of the endpoint protocols of one credential domain.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EndpointRegistryTests
{
	private static DeviceEndpointRegistry.Registration Entry(string key) => new(new() { Key = key, DefaultPort = 7 });

	/// <summary>Verifies that the registry of a domain without an endpoint protocol is there and empty.</summary>
	[Fact]
	public void AddNetTiller_Alone_HasAnEmptyRegistry()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		IDeviceEndpointRegistry registry = provider.GetRequiredService<IDeviceEndpointRegistry>();

		Assert.Empty(registry.Descriptors);
		Assert.False(registry.TryGet("echo", out DeviceEndpointDescriptor? missing));
		Assert.Null(missing);
		Assert.Same(registry, provider.GetRequiredService<IDeviceEndpointRegistry>());
	}

	/// <summary>Verifies that the list keeps the order, cannot be changed by the reader, and is looked up without regard to case.</summary>
	[Fact]
	public void Registry_ListsInOrder_IsReadOnly_AndFindsByKey()
	{
		DeviceEndpointRegistry registry = new([Entry("echo"), Entry("loopback")]);

		Assert.Equal(["echo", "loopback"], registry.Descriptors.Select(static item => item.Key));
		_ = Assert.Throws<NotSupportedException>(() => ((IList<DeviceEndpointDescriptor>)registry.Descriptors).Clear());
		Assert.True(registry.TryGet("LOOPBACK", out DeviceEndpointDescriptor? found));
		Assert.Equal("loopback", found.Key);
		Assert.Equal("key", Assert.Throws<ArgumentNullException>(() => registry.TryGet(null!, out _)).ParamName);
	}
}
