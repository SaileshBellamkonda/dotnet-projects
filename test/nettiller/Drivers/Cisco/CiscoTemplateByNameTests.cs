// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Pins, through a real container that uses the TextExtract template engine, that a replacement or a removal of one template of a Cisco platform is seen when the template is asked for by name, although the pack that is added first (the IOS pack)
/// reads the same source and answers that lookup.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoTemplateByNameTests
{
	private static ServiceProvider Host(Action<ITemplatesBuilder> templates)
	{
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTiller();
		_ = builder.ConfigureDrivers(static drivers => drivers.AddCiscoDrivers());
		_ = builder.UseTextExtractTemplates(templates);
		return services.BuildServiceProvider();
	}

	private static CiscoTemplateSample SampleOf(string key) => key switch
	{
		"xr" => CiscoTemplateSamples.Xr,
		"nxos" => CiscoTemplateSamples.Nxos,
		"asa" => CiscoTemplateSamples.Asa,
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static ITemplatesBuilder Update(ITemplatesBuilder templates, string key, string name, string content) => key switch
	{
		"xr" => templates.UpdateCiscoXrTemplate(name, content),
		"nxos" => templates.UpdateCiscoNxosTemplate(name, content),
		"asa" => templates.UpdateCiscoAsaTemplate(name, content),
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static ITemplatesBuilder Remove(ITemplatesBuilder templates, string key, string name) => key switch
	{
		"xr" => templates.RemoveCiscoXrTemplate(name),
		"nxos" => templates.RemoveCiscoNxosTemplate(name),
		"asa" => templates.RemoveCiscoAsaTemplate(name),
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static ParseOutcome ByName(ServiceProvider provider, CiscoTemplateSample sample) =>
		provider.GetRequiredService<ICliOutputParser>().TryParse(sample.Platform, sample.Command, sample.Output, hostname: null, templateName: sample.TemplateName);

	private static ParseOutcome ByLookup(ServiceProvider provider, CiscoTemplateSample sample) =>
		provider.GetRequiredService<ICliOutputParser>().TryParse(sample.Platform, sample.Command, sample.Output);

	private static string[] Flat(IReadOnlyList<IReadOnlyList<string>> records) => [.. records.Select(static lines => string.Join('\n', lines))];

	private static void AssertParsedAs(IReadOnlyList<IReadOnlyList<string>> records, ParseOutcome outcome)
	{
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(Flat(records), Flat(CiscoTemplateSamples.LinesOf(outcome)));
	}

	/// <summary>Verifies that a template that the verb of a platform replaced, after the four packs were added, is read with the new content when it is asked for by name, as by platform and command.</summary>
	/// <param name="key">The platform whose template is replaced.</param>
	[Theory]
	[InlineData("xr")]
	[InlineData("nxos")]
	[InlineData("asa")]
	public void AnUpdate_OfAPlatformThatWasNotAddedFirst_IsSeenByName(string key)
	{
		// Arrange
		CiscoTemplateSample sample = SampleOf(key);
		using ServiceProvider provider = Host(templates => Update(templates.AddCiscoTemplates(), key, sample.TemplateName, sample.UpdatedContent));

		// Act
		ParseOutcome byName = ByName(provider, sample);
		ParseOutcome byLookup = ByLookup(provider, sample);

		// Assert
		AssertParsedAs(sample.UpdatedRecords, byName);
		AssertParsedAs(sample.UpdatedRecords, byLookup);
	}

	/// <summary>Verifies that a template that the verb of a platform removed, after the four packs were added, is not served when it is asked for by name.</summary>
	/// <param name="key">The platform whose template is removed.</param>
	[Theory]
	[InlineData("xr")]
	[InlineData("nxos")]
	[InlineData("asa")]
	public void ARemoval_OfAPlatformThatWasNotAddedFirst_IsNotServedByName(string key)
	{
		// Arrange
		CiscoTemplateSample sample = SampleOf(key);
		using ServiceProvider provider = Host(templates => Remove(templates.AddCiscoTemplates(), key, sample.TemplateName));

		// Act
		ParseOutcome byName = ByName(provider, sample);
		ParseOutcome byLookup = ByLookup(provider, sample);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, byName.Status);
		Assert.Equal(ParseStatus.TemplateNotFound, byLookup.Status);
	}

	/// <summary>Verifies that removing the pack of a platform takes the change of its template with it, so the name is answered with the content of the package again.</summary>
	[Fact]
	public void RemovingThePackOfTheChange_ServesTheNameWithTheContentOfThePackage()
	{
		// Arrange
		CiscoTemplateSample sample = CiscoTemplateSamples.Xr;
		using ServiceProvider provider = Host(templates => templates.AddCiscoTemplates().UpdateCiscoXrTemplate(sample.TemplateName, sample.UpdatedContent).RemoveCiscoXrTemplates());

		// Act
		ParseOutcome byName = provider.GetRequiredService<ICliOutputParser>().TryParse(CiscoTemplateSamples.Ios.Platform, sample.Command, sample.Output, hostname: null, templateName: sample.TemplateName, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertParsedAs(sample.Records, byName);
	}
}
