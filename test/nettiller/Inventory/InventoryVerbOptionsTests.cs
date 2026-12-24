// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The options that a verb registers for its source: checked at the start of the host while the source is there, and replaced by a later call.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InventoryVerbOptionsTests
{
	[Fact]
	public void Add_OfAWrongSetting_FailsAtTheStartOfTheHost()
	{
		ServiceCollection services = Services(withSource: true);
		InventoryVerbOptions.Add<Sample>(services, static options => options.Text = string.Empty, new Validator(), IsSource);
		using ServiceProvider provider = services.BuildServiceProvider();

		_ = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);
	}

	// A source that was taken away must not stop the host over its settings.
	[Fact]
	public void Add_WithoutTheSource_ChecksNothing()
	{
		ServiceCollection services = Services(withSource: false);
		InventoryVerbOptions.Add<Sample>(services, static options => options.Text = string.Empty, new Validator(), IsSource);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Null(Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate));
	}

	// What an earlier call set must not be applied again, or an old credential could go to a new address. What the host set itself stays.
	[Fact]
	public void Add_ASecondTime_TakesTheEarlierSettingsAwayAndKeepsThoseOfTheHost()
	{
		ServiceCollection services = Services(withSource: true);
		_ = services.Configure<Sample>(static options => options.Applied.Add("host"));
		InventoryVerbOptions.Add<Sample>(services, static options => options.Applied.Add("first"), new Validator(), IsSource);

		InventoryVerbOptions.Add<Sample>(services, static options => options.Applied.Add("second"), new Validator(), IsSource);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(["host", "second"], provider.GetRequiredService<IOptions<Sample>>().Value.Applied);
		_ = Assert.Single(provider.GetServices<IValidateOptions<Sample>>());
	}

	private static bool IsSource(ServiceDescriptor descriptor) => descriptor.ServiceType == typeof(Marker);

	private static ServiceCollection Services(bool withSource)
	{
		ServiceCollection services = new();
		if (withSource)
		{
			_ = services.AddSingleton<Marker>();
		}

		return services;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
	private sealed class Marker;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
	private sealed class Sample
	{
		public string Text { get; set; } = "set";

		public List<string> Applied { get; } = [];
	}

	private sealed class Validator : IValidateOptions<Sample>
	{
		public ValidateOptionsResult Validate(string? name, Sample options) =>
			options.Text.Length > 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail("Text must be set.");
	}
}
