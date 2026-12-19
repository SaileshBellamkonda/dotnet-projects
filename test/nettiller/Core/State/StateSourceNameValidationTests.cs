// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests of the start-up check of the names of the state sources and the inventory sources. The sources that are added by type are known to the feature log by their type, and their name only once the container creates
/// them, so two packages that give different sources one name are found when the host starts, not when the verb is called.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StateSourceNameValidationTests : IDisposable
{
	private const string STATE_PROBLEM = "NetTiller feature problem on the seam 'state-source' (key 'cli'): Two different sources answer to this name, so only the first one registered would be used. Give each source a name of its own.";

	private const string INVENTORY_PROBLEM = "NetTiller feature problem on the seam 'inventory-source' (key 'files'): Two different sources answer to this name, so only the first one registered would be used. Give each source a name of its own.";

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider;
	}

	private static void Validate(IServiceProvider provider) => _ = provider.GetRequiredService<IOptions<FeatureValidationOptions>>().Value;

	/// <summary>
	/// Verifies that two different state sources with one name fail the start of the host, with fixed text that names the seam and the name, and that the case of the name does not tell them apart.
	/// </summary>
	[Fact]
	public void Validate_WithTwoDifferentStateSourcesOfOneName_Fails()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<OtherCliSource>());
		ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => Validate(provider));

		// Assert
		Assert.Equal([STATE_PROBLEM], failure.Failures);
	}

	/// <summary>
	/// Verifies that the same source added twice is one source and not a clash, and that sources with names of their own pass.
	/// </summary>
	[Fact]
	public void Validate_WithTheSameSourceTwiceAndOtherNames_Passes()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<CliSource>().AddStateSource<NetconfSource>());
		ServiceProvider provider = Build(services);

		// Act and Assert
		Validate(provider);
	}

	/// <summary>
	/// Verifies that two different inventory sources with one name fail the start of the host, whether they were added by type or as an instance.
	/// </summary>
	[Fact]
	public void Validate_WithTwoDifferentInventorySourcesOfOneName_Fails()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddInventorySource<FilesInventory>().AddInventorySource(new OtherFilesInventory()));
		ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => Validate(provider));

		// Assert
		Assert.Equal([INVENTORY_PROBLEM], failure.Failures);
	}

	/// <summary>
	/// Verifies that a state source and an inventory source may share a name, because they are different seams that are read from different registries.
	/// </summary>
	[Fact]
	public void Validate_WithAStateSourceAndAnInventorySourceOfOneName_Passes()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<FilesStateSource>().AddInventorySource<FilesInventory>());
		ServiceProvider provider = Build(services);

		// Act and Assert
		Validate(provider);
	}

	/// <summary>
	/// Verifies that a name that is not valid is left to the registry, which refuses it with its own fixed text when it is created, so the check does not report it twice.
	/// </summary>
	[Fact]
	public void Validate_WithASourceOfAnInvalidName_LeavesItToTheRegistry()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<BadNameSource>().AddStateSource<OtherBadNameSource>());
		ServiceProvider provider = Build(services);

		// Act and Assert
		Validate(provider);
		Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<StateSourceRegistry>());
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class CliSource : IStateSource
	{
		public string Name => "cli";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class OtherCliSource : IStateSource
	{
		public string Name => "CLI";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class NetconfSource : IStateSource
	{
		public string Name => "netconf";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FilesStateSource : IStateSource
	{
		public string Name => "files";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class BadNameSource : IStateSource
	{
		public string Name => "no way";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class OtherBadNameSource : IStateSource
	{
		public string Name => "no way";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FilesInventory : IDeviceInventorySource
	{
		public string Name => "files";

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.CompletedTask.ConfigureAwait(false);
			yield break;
		}
	}

	private sealed class OtherFilesInventory : IDeviceInventorySource
	{
		public string Name => "files";

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			await Task.CompletedTask.ConfigureAwait(false);
			yield break;
		}
	}
}
