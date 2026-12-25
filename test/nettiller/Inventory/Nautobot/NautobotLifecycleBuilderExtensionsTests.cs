// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Inventory.Lifecycle;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// The verb that registers the Nautobot lifecycle source.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NautobotLifecycleBuilderExtensionsTests : IDisposable
{
	private readonly StubNautobotServer _server = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => _server.Dispose();

	/// <summary>The two verbs of the package keep their options apart.</summary>
	[Fact]
	public async Task AddNautobotLifecycleSource_NextToTheInventoryVerb_ReadsItsOwnServer()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state => state
			.AddNautobotInventorySource(options =>
			{
				options.BaseAddress = new Uri("https://inventory.example.net/");
				options.Token = NautobotTestData.TOKEN;
				options.AllowAnyHost = true;
			})
			.AddNautobotLifecycleSource(options => Configure(options)));
		await using ServiceProvider provider = services.BuildServiceProvider();

		IDeviceLifecycleSource source = Assert.Single(provider.GetServices<IDeviceLifecycleSource>());

		Assert.Equal(2, (await ReadAsync(source)).Count);
		Assert.All(_server.Requests, static request => Assert.Equal("nautobot.example.net", request.Host));
	}

	[Fact]
	public void AddNautobotLifecycleSource_ASecondCall_Throws()
	{
		ServiceCollection services = new();

		_ = services.AddNetTiller().ConfigureState(state =>
		{
			_ = state.AddNautobotLifecycleSource(options => Configure(options));

			InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => state.AddNautobotLifecycleSource(options => Configure(options)));
			Assert.Contains("AddLifecycleSource", failure.Message, StringComparison.Ordinal);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AddNautobotLifecycleSource_WithASecondServerAsAnInstance_RegistersBoth(bool instanceFirst)
	{
		using NautobotLifecycleSource second = new(NautobotLifecycleSourceTests.Options(static options => options.Name = "west"), _server);
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state =>
		{
			if (instanceFirst)
			{
				_ = state.AddLifecycleSource(second);
			}

			_ = state.AddNautobotLifecycleSource(options => Configure(options));
			if (!instanceFirst)
			{
				_ = state.AddLifecycleSource(second);
			}
		});
		await using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(["nautobot", "west"], provider.GetServices<IDeviceLifecycleSource>().Select(static source => source.Name).Order(StringComparer.Ordinal));
	}

	// Were the first options still applied, the second server could get the first token.
	[Fact]
	public async Task AddNautobotLifecycleSource_AfterARemoval_TakesTheNewOptionsOnly()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state => state
			.AddNautobotLifecycleSource(options =>
			{
				Configure(options);
				options.Name = "old";
			})
			.RemoveLifecycleSource<NautobotLifecycleSource>()
			.AddNautobotLifecycleSource(options => Configure(options)));
		await using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal("nautobot", Assert.Single(provider.GetServices<IDeviceLifecycleSource>()).Name);
	}

	[Fact]
	public async Task AddNautobotLifecycleSource_WithAWrongSetting_FailsAtTheStartOfTheHost()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state => state.AddNautobotLifecycleSource(static options => options.Token = NautobotTestData.TOKEN));
		await using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("BaseAddress", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-token", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RemoveLifecycleSource_OfASourceWithAWrongSetting_LetsTheHostStart()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state => state
			.AddNautobotLifecycleSource(static options => options.Name = "two words")
			.RemoveLifecycleSource<NautobotLifecycleSource>());
		await using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Null(Record.Exception(() => provider.GetService<IStartupValidator>()?.Validate()));
	}

	[Fact]
	public void AddNautobotLifecycleSource_WithoutAnArgument_Throws()
	{
		_ = Assert.Throws<ArgumentNullException>(static () => NautobotLifecycleBuilderExtensions.AddNautobotLifecycleSource(null!, static _ => { }));

		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(static state => Assert.Throws<ArgumentNullException>(() => state.AddNautobotLifecycleSource(null!)));
	}

	private static async Task<List<DeviceLifecycleRecord>> ReadAsync(IDeviceLifecycleSource source)
	{
		List<DeviceLifecycleRecord> records = [];
		await foreach (DeviceLifecycleRecord record in source.ListAsync(Ct))
		{
			records.Add(record);
		}

		return records;
	}

	private void Configure(NautobotLifecycleOptions options)
	{
		options.BaseAddress = new Uri("https://nautobot.example.net/");
		options.Token = NautobotTestData.TOKEN;
		options.Handler = _server;
	}
}
