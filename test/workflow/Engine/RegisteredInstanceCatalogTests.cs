// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="RegisteredInstanceCatalog{T}"/>'s name+version registration/resolution contract,
/// scoped per advisor review to exactly what a dispatcher needs: register once, resolve by exact
/// name+version, fail loudly on either a duplicate registration or an unresolvable lookup.
/// </summary>
public sealed class RegisteredInstanceCatalogTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateInstance_ResolvesByExactNameAndVersion()
	{
		RegisteredInstanceCatalog<string> catalog = new();
		catalog.Add(new InstanceFactory<string>("Greeter", "1.0", static _ => "hello-v1"));
		catalog.Add(new InstanceFactory<string>("Greeter", "2.0", static _ => "hello-v2"));

		Assert.Equal("hello-v1", catalog.CreateInstance("Greeter", "1.0", serviceProvider: null));
		Assert.Equal("hello-v2", catalog.CreateInstance("Greeter", "2.0", serviceProvider: null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateInstance_TreatsNullAndEmptyVersionAsTheSameRegistration()
	{
		RegisteredInstanceCatalog<string> catalog = new();
		catalog.Add(new InstanceFactory<string>("Greeter", version: null, static _ => "hello-unversioned"));

		Assert.Equal("hello-unversioned", catalog.CreateInstance("Greeter", string.Empty, serviceProvider: null));
		Assert.Equal("hello-unversioned", catalog.CreateInstance("Greeter", version: null, serviceProvider: null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateInstance_PassesTheServiceProviderThrough()
	{
		RegisteredInstanceCatalog<IServiceProvider?> catalog = new();
		catalog.Add(new InstanceFactory<IServiceProvider?>("Echo", version: null, static sp => sp));

		IServiceProvider marker = new FakeServiceProvider();
		Assert.Same(marker, catalog.CreateInstance("Echo", version: null, marker));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Add_ThrowsOnADuplicateNameAndVersion()
	{
		RegisteredInstanceCatalog<string> catalog = new();
		catalog.Add(new InstanceFactory<string>("Greeter", "1.0", static _ => "first"));

		Assert.Throws<InvalidOperationException>(() => catalog.Add(new InstanceFactory<string>("Greeter", "1.0", static _ => "second")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateInstance_ThrowsWhenNothingIsRegistered()
	{
		RegisteredInstanceCatalog<string> catalog = new();

		Assert.Throws<KeyNotFoundException>(() => catalog.CreateInstance("Missing", version: null, serviceProvider: null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryGet_ReturnsFalseWithoutThrowingWhenNothingIsRegistered()
	{
		RegisteredInstanceCatalog<string> catalog = new();

		Assert.False(catalog.TryGet("Missing", version: null, out InstanceFactory<string>? factory));
		Assert.Null(factory);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateInstance_DoesNotFallBackAcrossDifferentVersions()
	{
		RegisteredInstanceCatalog<string> catalog = new();
		catalog.Add(new InstanceFactory<string>("Greeter", "1.0", static _ => "hello-v1"));

		Assert.Throws<KeyNotFoundException>(() => catalog.CreateInstance("Greeter", "2.0", serviceProvider: null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Names_IsEmptyForANewCatalog()
	{
		RegisteredInstanceCatalog<string> catalog = new();

		Assert.Empty(catalog.Names);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Names_ReturnsEachRegisteredNameOnceRegardlessOfHowManyVersions()
	{
		RegisteredInstanceCatalog<string> catalog = new();
		catalog.Add(new InstanceFactory<string>("Greeter", "1.0", static _ => "hello-v1"));
		catalog.Add(new InstanceFactory<string>("Greeter", "2.0", static _ => "hello-v2"));
		catalog.Add(new InstanceFactory<string>("Farewell", version: null, static _ => "bye"));

		Assert.Equal(["Greeter", "Farewell"], catalog.Names);
	}

	private sealed class FakeServiceProvider : IServiceProvider
	{
		public object? GetService(Type serviceType) => null;
	}
}
