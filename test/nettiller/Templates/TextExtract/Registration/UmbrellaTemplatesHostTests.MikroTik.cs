// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0001 // The tests call the verbs of the experimental Huawei package.

using GoldBull.NetTiller.Templates.TextExtract.Parsing;
using GoldBull.NetTiller.Templates.TextExtract.Providers;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.SelectingTemplateEngine;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

public sealed partial class UmbrellaTemplatesHostTests
{
	/// <summary>
	/// Verifies, on the real builder, that the verb of the MikroTik package adds the pack: a host that adds it parses the output of a MikroTik command with the template of the package.
	/// </summary>
	[Fact]
	public void AddMikroTikTemplates_OnTheRealEngine_ServesTheTemplatesOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);

		// Assert
		Assert.Equal("textextract:name=lab-router", AnswerOf(outcome));
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack removes it: nothing is served for the platform afterwards.
	/// </summary>
	[Fact]
	public void RemoveMikroTikTemplates_AfterTheAdd_LeavesNoTemplateForThePlatform()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddMikroTikTemplates().RemoveMikroTikTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template replaces it for the platform of the package: the record that the host gets has the field of the new template and not the field of the template of the package.
	/// </summary>
	[Fact]
	public void UpdateMikroTikTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePackage()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddMikroTikTemplates().UpdateMikroTikTemplate(IDENTITY_TEMPLATE, UPDATED_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);

		// Assert
		Assert.Equal("textextract:host=lab-router", AnswerOf(outcome));
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still read by its own template.
	/// </summary>
	[Fact]
	public void RemoveMikroTikTemplate_OnTheRealEngine_RemovesThatTemplateOnly()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddMikroTikTemplates().RemoveMikroTikTemplate(IDENTITY_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome removed = Identity(provider);
		ParseOutcome other = provider.GetRequiredService<ICliOutputParser>().TryParse(MIKROTIK, "/ip arp print terse without-paging", "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}

	/// <summary>
	/// Verifies that a host that only selects TextExtract, with no templates added, gets no template for a MikroTik command, because the bundle of the engine does not hold the templates of the platform.
	/// </summary>
	[Fact]
	public void AHostThatOnlySelectsTextExtract_GetsNoTemplateForMikroTik()
	{
		// Arrange
		ServiceCollection services = Host(static _ => { });

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies that the pack of the MikroTik package is served only while a driver for its platform is registered: with the driver of the package removed from the drivers, the same host gets no template for the MikroTik command, and with the
	/// driver it does.
	/// </summary>
	/// <param name="withDriver">Whether the driver of the MikroTik package is registered.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ThePackIsServedOnlyWhileTheMikroTikDriverIsRegistered(bool withDriver)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (!withDriver)
		{
			_ = builder.ConfigureDrivers(static drivers => drivers.RemoveMikroTikDriver());
		}

		_ = builder.UseTextExtractTemplates(static templates => templates.AddMikroTikTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Identity(provider);

		// Assert
		Assert.Equal(withDriver ? ParseStatus.Parsed : ParseStatus.TemplateNotFound, outcome.Status);
	}
}
