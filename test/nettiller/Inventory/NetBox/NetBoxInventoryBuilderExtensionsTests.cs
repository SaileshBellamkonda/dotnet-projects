// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The verb that registers a NetBox source, over a server in memory.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetBoxInventoryBuilderExtensionsTests : IDisposable
{
	private readonly StubNetBoxServer _server = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => _server.Dispose();

	[Fact]
	public async Task AddNetBoxInventorySource_RegistersASourceThatListsTheServer()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state => state.AddNetBoxInventorySource(options => Configure(options)));
		await using ServiceProvider provider = services.BuildServiceProvider();

		IDeviceInventorySource source = Assert.Single(provider.GetRequiredService<InventorySourceRegistry>().All);

		Assert.Equal(NetBoxTestData.ListedEntries(), await ListAsync(source));
	}

	[Fact]
	public void AddNetBoxInventorySource_ASecondCall_Throws()
	{
		ServiceCollection services = new();

		_ = services.AddNetTiller().ConfigureState(state =>
		{
			_ = state.AddNetBoxInventorySource(options => Configure(options));

			InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => state.AddNetBoxInventorySource(options => Configure(options, "west")));
			Assert.Contains("AddInventorySource", failure.Message, StringComparison.Ordinal);
		});
	}

	/// <summary>An instance of the type that is there before must not stand for the source of the verb, which would then be dropped without a word.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AddNetBoxInventorySource_WithASecondServerAsAnInstance_ListsBothWithKeysOfTheirOwn(bool instanceFirst)
	{
		NetBoxInventoryOptions west = NetBoxTestData.Options(static options => options.Name = "west");
		using NetBoxInventorySource second = new(west, _server);
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state =>
		{
			if (instanceFirst)
			{
				_ = state.AddInventorySource(second);
			}

			_ = state.AddNetBoxInventorySource(options => Configure(options));
			if (!instanceFirst)
			{
				_ = state.AddInventorySource(second);
			}
		});
		await using ServiceProvider provider = services.BuildServiceProvider();

		InventorySourceRegistry registry = provider.GetRequiredService<InventorySourceRegistry>();

		Assert.Equal(2, registry.All.Count);
		Assert.Equal(["netbox:netbox:1", "netbox:netbox:2"], (await ListAsync(registry.Find("netbox")!)).Select(static entry => entry.DeviceKey));
		Assert.Equal(["netbox:west:1", "netbox:west:2"], (await ListAsync(registry.Find("west")!)).Select(static entry => entry.DeviceKey));
	}

	[Fact]
	public async Task RemoveInventorySource_TakesTheSourceOfTheVerbAway()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state => state
			.AddNetBoxInventorySource(options => Configure(options))
			.RemoveInventorySource<NetBoxInventorySource>());
		await using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(provider.GetServices<IDeviceInventorySource>());
	}

	// Were the first options still applied, the second server could get the first token.
	[Fact]
	public async Task AddNetBoxInventorySource_AfterARemoval_TakesTheNewOptionsOnly()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state => state
			.AddNetBoxInventorySource(options =>
			{
				Configure(options, "old");
				options.AllowAnyHost = false;
				options.AllowedHosts.Add("old.example.net");
			})
			.RemoveInventorySource<NetBoxInventorySource>()
			.AddNetBoxInventorySource(options =>
			{
				Configure(options);
				options.BaseAddress = new Uri("https://new.example.net/");
			}));
		await using ServiceProvider provider = services.BuildServiceProvider();

		IDeviceInventorySource source = Assert.Single(provider.GetRequiredService<InventorySourceRegistry>().All);

		Assert.Equal("netbox", source.Name);
		Assert.NotEmpty(await ListAsync(source));
		Assert.All(_server.Requests, static request => Assert.Equal("new.example.net", request.Host));
	}

	[Fact]
	public async Task AddNetBoxInventorySource_WithAWrongSetting_FailsAtTheStartOfTheHost()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state => state.AddNetBoxInventorySource(static options => options.Name = "two words"));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// The check of the source names makes the source too, so the same refusal can come twice.
		Exception failure = Assert.ThrowsAny<Exception>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.All(failure is AggregateException several ? several.InnerExceptions : [failure], static one => Assert.IsType<OptionsValidationException>(one));
		Assert.Contains("BaseAddress", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Name", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AddNetBoxInventorySource_WithoutAnArgument_Throws()
	{
		_ = Assert.Throws<ArgumentNullException>(static () => NetBoxInventoryBuilderExtensions.AddNetBoxInventorySource(null!, static _ => { }));

		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(static state => Assert.Throws<ArgumentNullException>(() => state.AddNetBoxInventorySource(null!)));
	}

	/// <summary>A source that was taken away must not stop the host over its settings.</summary>
	[Fact]
	public async Task RemoveInventorySource_OfASourceWithAWrongSetting_LetsTheHostStart()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state => state
			.AddNetBoxInventorySource(static options => options.Name = "two words")
			.RemoveInventorySource<NetBoxInventorySource>());
		await using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Null(Record.Exception(() => provider.GetService<IStartupValidator>()?.Validate()));
	}

	private static async Task<List<DeviceInventoryEntry>> ListAsync(IDeviceInventorySource source)
	{
		List<DeviceInventoryEntry> entries = [];
		await foreach (DeviceInventoryEntry entry in source.ListAsync(Ct))
		{
			entries.Add(entry);
		}

		return entries;
	}

	// The settings of NetBoxTestData, on the options that the verb makes.
	private void Configure(NetBoxInventoryOptions options, string name = NetBoxInventoryOptions.DEFAULT_NAME)
	{
		NetBoxInventoryOptions data = NetBoxTestData.Options();
		options.Name = name;
		options.BaseAddress = data.BaseAddress;
		options.Token = data.Token;
		options.AllowAnyHost = data.AllowAnyHost;
		foreach ((string platform, string deviceType) in data.PlatformMap)
		{
			options.PlatformMap[platform] = deviceType;
		}

		options.Handler = _server;
	}
}
