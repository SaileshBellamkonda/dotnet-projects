// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Parsing;
using GoldBull.NetTiller.Templates.TextExtract.Providers;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.SelectingTemplateEngine;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

public sealed partial class CiscoTemplatesHostTests
{
	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the four packs removes them: nothing is served for the four platforms afterwards, and the lookup gives the text of a missing template.
	/// </summary>
	[Fact]
	public void RemoveCiscoTemplates_AfterTheAdd_LeavesNoTemplateForTheFourPlatforms()
	{
		// Arrange
		ServiceCollection services = Host(static templates => templates.AddCiscoTemplates().RemoveCiscoTemplates());

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = Parse(provider, IOS);

		// Assert
		Assert.Empty(ServedPlatforms(provider));
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Equal(NO_TEMPLATE_TEXT, outcome.Error);
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes the pack of one platform removes that pack and no other: the other three platforms are still served.
	/// </summary>
	/// <param name="removed">The platform whose pack is removed.</param>
	/// <param name="expectedServed">The platforms that are still served, in ordinal order, joined with a comma.</param>
	[Theory]
	[InlineData("cisco_asa", "cisco_ios,cisco_nxos,cisco_xr")]
	[InlineData("cisco_ios", "cisco_asa,cisco_nxos,cisco_xr")]
	[InlineData("cisco_nxos", "cisco_asa,cisco_ios,cisco_xr")]
	[InlineData("cisco_xr", "cisco_asa,cisco_ios,cisco_nxos")]
	public void RemoveCiscoPlatformTemplates_AfterTheAddOfAllFour_RemovesThatPackOnly(string removed, string expectedServed)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expectedServed);
		ServiceCollection services = Host(templates => RemovePack(templates.AddCiscoTemplates(), removed));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		string[] platforms = ServedPlatforms(provider);

		// Assert
		Assert.Equal(expectedServed.Split(','), platforms);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that replaces one template of a pack replaces it for the platform: the record that the host gets has the field of the new template and not the fields of the template of the package.
	/// </summary>
	/// <param name="platform">The template platform of the pack.</param>
	/// <param name="template">The name of the template of the pack that is replaced.</param>
	[Theory]
	[InlineData("cisco_asa", "cisco_asa_show_version")]
	[InlineData("cisco_ios", "cisco_ios_show_version")]
	[InlineData("cisco_nxos", "cisco_nxos_show_version")]
	[InlineData("cisco_xr", "cisco_xr_show_version")]
	public void UpdateCiscoPlatformTemplate_OnTheRealEngine_ReplacesTheTemplateOfThePack(string platform, string template)
	{
		// Arrange
		ServiceCollection services = Host(templates => UpdateTemplate(AddPack(templates, platform), platform, template, UPDATED_TEMPLATE));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = provider.GetRequiredService<ICliOutputParser>().TryParse(platform, "show version", BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		ParsedRecord record = Assert.Single(outcome.Records);
		Assert.Equal(["release"], record.Values.Keys);
		Assert.Equal("15.2(4)E7", record.Values["release"]);
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies, on the real builder, that the verb that removes one template of a pack removes that template and no other: the command of the removed template has no template, and the command of another template of the pack is still read by its
	/// own template.
	/// </summary>
	/// <param name="platform">The template platform of the pack.</param>
	/// <param name="template">The name of the template of the pack that is removed.</param>
	/// <param name="command">The command of the removed template.</param>
	/// <param name="otherCommand">A command of another template of the pack.</param>
	[Theory]
	[InlineData("cisco_asa", "cisco_asa_show_version", "show version", "show module")]
	[InlineData("cisco_ios", "cisco_ios_show_version", "show version", "show ip interface")]
	[InlineData("cisco_nxos", "cisco_nxos_show_version", "show version", "show ip pim neighbor vrf all")]
	[InlineData("cisco_xr", "cisco_xr_show_version", "show version", "show bgp neighbors")]
	public void RemoveCiscoPlatformTemplate_OnTheRealEngine_RemovesThatTemplateOnly(string platform, string template, string command, string otherCommand)
	{
		// Arrange
		ServiceCollection services = Host(templates => RemoveTemplate(AddPack(templates, platform), platform, template));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();
		ParseOutcome removed = parser.TryParse(platform, command, BundleSamples.SHOW_VERSION, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome other = parser.TryParse(platform, otherCommand, "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, removed.Status);
		Assert.NotEqual(ParseStatus.TemplateNotFound, other.Status);
	}
}
