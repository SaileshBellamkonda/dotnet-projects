// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// What the verb that registers a Nautobot source checks when the host starts, also after the source was taken away again.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NautobotInventoryBuilderExtensionsTests
{
	[Fact]
	public async Task AddNautobotInventorySource_WithAWrongSetting_FailsAtTheStartOfTheHost()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state => state.AddNautobotInventorySource(static options => options.Name = "two words"));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// The check of the source names makes the source too, so the same refusal can come twice.
		Exception failure = Assert.ThrowsAny<Exception>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.All(failure is AggregateException several ? several.InnerExceptions : [failure], static one => Assert.IsType<OptionsValidationException>(one));
		Assert.Contains("BaseAddress", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Name", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>A source that was taken away must not stop the host over its settings.</summary>
	[Fact]
	public async Task RemoveInventorySource_OfASourceWithAWrongSetting_LetsTheHostStart()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state => state
			.AddNautobotInventorySource(static options => options.Name = "two words")
			.RemoveInventorySource<NautobotInventorySource>());
		await using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(provider.GetServices<IDeviceInventorySource>());
		Assert.Null(Record.Exception(() => provider.GetService<IStartupValidator>()?.Validate()));
	}
}
