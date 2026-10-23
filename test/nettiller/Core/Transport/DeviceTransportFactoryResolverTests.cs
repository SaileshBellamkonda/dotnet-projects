// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the diagnosis <see cref="DeviceTransportFactoryResolver"/> gives for a transport that cannot be found: that no transport of that kind is registered in the credential domain (one fixed text for every name, which
/// points at the <c>Use...Protocol</c> verbs).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceTransportFactoryResolverTests
{
	private const string SECRET_NAME = "acme-secret-7";

	/// <summary>
	/// Verifies that one message is thrown for a name that nothing is registered for, whatever the name is (the first-party names included) and even when factories of other names are registered.
	/// </summary>
	/// <param name="asked">The name that was asked for.</param>
	[Theory]
	[InlineData("acmeline")]
	[InlineData("ssh")]
	[InlineData("telnet")]
	public void Resolve_ForANameNothingIsRegisteredFor_ThrowsTheMissingMessage(string asked)
	{
		// Act
		DeviceUnsupportedException withoutFactories = Assert.Throws<DeviceUnsupportedException>(() => DeviceTransportFactoryResolver.Resolve([], asked));
		DeviceUnsupportedException withOther = Assert.Throws<DeviceUnsupportedException>(() => DeviceTransportFactoryResolver.Resolve([new FakeFactory("other")], asked));

		// Assert
		Assert.Equal(DeviceTransportFactoryResolver.MISSING, withoutFactories.Message);
		Assert.Equal(DeviceTransportFactoryResolver.MISSING, withOther.Message);
	}

	/// <summary>
	/// Verifies that a registered factory is returned, whatever its name.
	/// </summary>
	[Fact]
	public void Resolve_WithARegisteredFactory_ReturnsIt()
	{
		// Arrange
		FakeFactory factory = new("acmeline");

		// Act
		IDeviceTransportFactory resolved = DeviceTransportFactoryResolver.Resolve([factory], "acmeline");

		// Assert
		Assert.Same(factory, resolved);
	}

	/// <summary>
	/// Verifies that the resolver refuses a missing list of factories.
	/// </summary>
	[Fact]
	public void Resolve_WithNoListOfFactories_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => DeviceTransportFactoryResolver.Resolve(null!, "acmeline"));
	}

	/// <summary>
	/// Verifies that the message of the resolver does not echo the name that was asked for, and that the source builds none of its messages from a value.
	/// </summary>
	[Fact]
	public void Messages_NeverEchoTheName()
	{
		// Act
		string missing = Assert.Throws<DeviceUnsupportedException>(static () => DeviceTransportFactoryResolver.Resolve([], SECRET_NAME)).Message;
		string source = ContractSources.ReadProduct("Transport/DeviceTransportFactoryResolver.cs");

		// Assert
		Assert.Equal(DeviceTransportFactoryResolver.MISSING, missing);
		Assert.DoesNotContain(SECRET_NAME, missing, StringComparison.Ordinal);
		Assert.DoesNotContain("$\"", source, StringComparison.Ordinal);
		Assert.DoesNotContain("string.Format", source, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that when several factories carry one name, ignoring case, the one registered last wins, and that another name still finds its own factory.
	/// </summary>
	[Fact]
	public void Resolve_WithSeveralFactoriesOfOneName_PicksTheLastOneIgnoringCase()
	{
		// Arrange
		FakeFactory first = new("ssh");
		FakeFactory second = new("SSH");
		FakeFactory other = new("serial");

		// Act
		IDeviceTransportFactory resolved = DeviceTransportFactoryResolver.Resolve([first, other, second], "Ssh");
		IDeviceTransportFactory resolvedOther = DeviceTransportFactoryResolver.Resolve([first, other, second], "serial");

		// Assert
		Assert.Same(second, resolved);
		Assert.Same(other, resolvedOther);
	}

	/// <summary>
	/// Verifies that the diagnosis of a missing factory is one fixed message that points at the <c>Use...Protocol</c> verbs and names neither a package nor a protocol, whatever the name, its case and the white space around it.
	/// </summary>
	/// <param name="name">The name that was asked for.</param>
	[Theory]
	[InlineData("ssh")]
	[InlineData(" TELNET ")]
	[InlineData("serial")]
	public void Resolve_ForAMissingFactory_IsAFixedMessageThatPointsAtTheUseProtocolVerbs(string name)
	{
		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => DeviceTransportFactoryResolver.Resolve([], name));

		// Assert
		Assert.Equal(DeviceTransportFactoryResolver.MISSING, failure.Message);
		Assert.Equal("No transport is registered for the requested session protocol in this credential domain. Select its session protocol with the matching Use...Protocol verb on the NetTiller builder.", failure.Message);
		Assert.DoesNotContain("package", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("ssh", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("telnet", failure.Message, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies that the overload without filtered names refuses a blank name.
	/// </summary>
	[Fact]
	public void Resolve_WithABlankName_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentException>(static () => DeviceTransportFactoryResolver.Resolve([], " "));
	}

	private sealed class FakeFactory(string name) : IDeviceTransportFactory
	{
		public string Name { get; } = name;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();
	}
}
