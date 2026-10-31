// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Pins, through a real container that uses the TextExtract template engine, what the verbs that replace and remove one template do when they are given the name of a template of ANOTHER Cisco platform.
/// </summary>
/// <remarks>
/// The four packs of the package read one source that lists the templates of all four platforms, and the engine accepts the replacement or the removal of a template when a pack that declares the platform lists its name. A name of another Cisco platform
/// is therefore accepted without a finding and changes no lookup by platform and command, because no catalog row of the platform names the template; a lookup by name, which has no platform, does see it. The rows below record both, next to the
/// behaviour for a name that no pack lists (a problem for a replacement, information for a removal), so that a change of either is a deliberate change of this test.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoTemplateCrossPlatformTests
{
	private const string SEAM = "template-engine";

	private const string ENGINE_OWNER = "GoldBull.NetTiller.Templates.TextExtract";

	private const string UPDATE_OF_ABSENT_TEXT = "There was no template of this name for this platform in a template pack, so this call changed nothing.";

	private const string REMOVE_OF_ABSENT_TEXT = "No pack holds this template, so nothing changed; templates of a directory or a provider are not removed by this call.";

	private static ServiceProvider Host(Action<ITemplatesBuilder> templates)
	{
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTiller();
		_ = builder.ConfigureDrivers(static drivers => drivers.AddCiscoDrivers());
		_ = builder.UseTextExtractTemplates(templates);
		return services.BuildServiceProvider();
	}

	private static FeatureFinding[] EngineFindingsOf(ServiceProvider provider) => [.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM)];

	private static ParseOutcome ByName(ServiceProvider provider, CiscoTemplateSample sample) =>
		provider.GetRequiredService<ICliOutputParser>().TryParse(sample.Platform, sample.Command, sample.Output, hostname: null, templateName: sample.TemplateName);

	private static string[] Flat(IReadOnlyList<IReadOnlyList<string>> records) => [.. records.Select(static lines => string.Join('\n', lines))];

	private static void AssertEveryPlatformParsesAsBefore(ServiceProvider provider)
	{
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();
		Assert.All(
			CiscoTemplateSamples.All,
			sample =>
			{
				ParseOutcome outcome = parser.TryParse(sample.Platform, sample.Command, sample.Output);
				Assert.Equal(ParseStatus.Parsed, outcome.Status);
				Assert.Equal(Flat(sample.Records), Flat(CiscoTemplateSamples.LinesOf(outcome)));
			});
	}

	/// <summary>
	/// Verifies that replacing, through the verb of one platform, a template that belongs to another Cisco platform is accepted with no finding of any severity, that the template asked for by name is read with the new content, and that all four
	/// platforms, asked by platform and command after the name, still parse their outputs to the records of the original templates.
	/// </summary>
	/// <param name="verbKey">The platform whose verb is called: <c>xr</c>, <c>nxos</c> or <c>asa</c>.</param>
	[Theory]
	[InlineData("xr")]
	[InlineData("nxos")]
	[InlineData("asa")]
	public void UpdateTheTemplateVerbOfOnePlatform_WithTheNameOfAnIosTemplate_ChangesTheNameAndNoLookupByPlatform(string verbKey)
	{
		// Arrange
		CiscoTemplateSample ios = CiscoTemplateSamples.Ios;
		using ServiceProvider provider = Host(templates =>
		{
			_ = templates.AddCiscoTemplates();
			_ = verbKey switch
			{
				"xr" => templates.UpdateCiscoXrTemplate(ios.TemplateName, ios.UpdatedContent),
				"nxos" => templates.UpdateCiscoNxosTemplate(ios.TemplateName, ios.UpdatedContent),
				_ => templates.UpdateCiscoAsaTemplate(ios.TemplateName, ios.UpdatedContent),
			};
		});

		// Act
		ParseOutcome byName = ByName(provider, ios);

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Empty(EngineFindingsOf(provider));
		Assert.Equal(ParseStatus.Parsed, byName.Status);
		Assert.Equal(Flat(ios.UpdatedRecords), Flat(CiscoTemplateSamples.LinesOf(byName)));
		AssertEveryPlatformParsesAsBefore(provider);
	}

	/// <summary>
	/// Verifies that removing, through the verb of another platform, a template that belongs to the IOS platform is accepted with no finding of any severity, that the template asked for by name is then not found, and that all four platforms still
	/// parse their outputs, by platform and command, to the records of the original templates.
	/// </summary>
	/// <param name="verbKey">The platform whose verb is called: <c>xr</c>, <c>nxos</c> or <c>asa</c>.</param>
	[Theory]
	[InlineData("xr")]
	[InlineData("nxos")]
	[InlineData("asa")]
	public void RemoveTheTemplateVerbOfOnePlatform_WithTheNameOfAnIosTemplate_HidesTheNameAndNoLookupByPlatform(string verbKey)
	{
		// Arrange
		CiscoTemplateSample ios = CiscoTemplateSamples.Ios;
		using ServiceProvider provider = Host(templates =>
		{
			_ = templates.AddCiscoTemplates();
			_ = verbKey switch
			{
				"xr" => templates.RemoveCiscoXrTemplate(ios.TemplateName),
				"nxos" => templates.RemoveCiscoNxosTemplate(ios.TemplateName),
				_ => templates.RemoveCiscoAsaTemplate(ios.TemplateName),
			};
		});

		// Act
		ParseOutcome byName = ByName(provider, ios);

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Empty(EngineFindingsOf(provider));
		Assert.Equal(ParseStatus.TemplateNotFound, byName.Status);
		AssertEveryPlatformParsesAsBefore(provider);
	}

	/// <summary>
	/// Verifies the contrast with a name that no pack lists: replacing it is a problem of the feature log with fixed text that names the platform and the name, and removing it is information with fixed text; both change nothing.
	/// </summary>
	[Fact]
	public void UpdateAndRemove_WithANameNoPackLists_AreAProblemAndInformationAndChangeNothing()
	{
		// Arrange
		using ServiceProvider provider = Host(static templates => templates.AddCiscoTemplates().UpdateCiscoXrTemplate("cisco_xr_show_nothing", CiscoTemplateSamples.Xr.UpdatedContent).RemoveCiscoXrTemplate("cisco_xr_show_nothing_else"));

		// Act
		FeatureFinding problem = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		FeatureFinding[] findings = EngineFindingsOf(provider);

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, "cisco_xr.cisco_xr_show_nothing", null, FeatureSeverity.Problem, UPDATE_OF_ABSENT_TEXT, ENGINE_OWNER), problem);
		Assert.Equal(
			[
				problem,
				new FeatureFinding(SEAM, "cisco_xr.cisco_xr_show_nothing_else", null, FeatureSeverity.Information, REMOVE_OF_ABSENT_TEXT, ENGINE_OWNER),
			],
			findings);
		AssertEveryPlatformParsesAsBefore(provider);
	}
}
