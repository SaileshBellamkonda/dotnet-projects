// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Tests of the validator of the sources that have no setting beyond those of the server they read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InventoryServerOptionsValidatorTests
{
	private const string SECRET = "secret-token";

	private readonly InventoryServerOptionsValidator<Sample> _validator = new();

	[Fact]
	public void Validate_SettingsThatPass_Succeed()
	{
		Sample options = Valid();

		Assert.True(_validator.Validate(Options.DefaultName, options).Succeeded);
		Assert.Same(options, _validator.Checked(options));
	}

	[Fact]
	public void Validate_WrongSettings_NamesEveryOne()
	{
		Sample options = Valid();
		options.Name = "two words";
		options.BaseAddress = null;

		ValidateOptionsResult result = _validator.Validate(Options.DefaultName, options);
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => _validator.Checked(options));

		Assert.True(result.Failed);
		Assert.Equal(2, failure.Failures.Count());
		Assert.Contains("Name", failure.Message, StringComparison.Ordinal);
		Assert.Contains("BaseAddress", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, failure.Message, StringComparison.Ordinal);
		Assert.Equal(typeof(Sample), failure.OptionsType);
	}

	private static Sample Valid() => new() { BaseAddress = new Uri("https://inventory.example/"), Token = SECRET };

	private sealed class Sample() : InventoryServerOptions("sample");
}
