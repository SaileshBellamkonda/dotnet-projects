// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplatePackVerbs;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplateProviderHosts;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of <c>AddTemplateProvider</c> through the verbs of template packages: verbs that add providers are called on the builder of the default domain and of keyed domains, before and after the call that selects the sources.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateProviderPackVerbTests
{
	private static string[] LabelsOf(ICliOutputParser parser) => [LabelOf(Parse(parser, FIRST_COMMAND)), LabelOf(Parse(parser, SECOND_COMMAND)), LabelOf(Parse(parser, THIRD_COMMAND))];

	/// <summary>Two packages whose verbs add providers are composed in the order the verbs were called, and neither loses a command.</summary>
	[Fact]
	public void PackVerbs_TwoPackages_AreComposedInTheOrderTheyWereAdded()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddPackA().AddPackB();
		using ServiceProvider provider = Build(services);

		// Act
		string[] labels = LabelsOf(provider.GetRequiredService<ICliOutputParser>());

		// Assert
		Assert.Equal(["a", "a", "b"], labels);
	}

	/// <summary>The order of the calls decides: called the other way round, the other package decides a command that both cover.</summary>
	[Fact]
	public void PackVerbs_TwoPackagesAddedTheOtherWayRound_ChangeTheOrder()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddPackB().AddPackA();
		using ServiceProvider provider = Build(services);

		// Act
		string[] labels = LabelsOf(provider.GetRequiredService<ICliOutputParser>());

		// Assert
		Assert.Equal(["b", "a", "b"], labels);
	}

	/// <summary>Verbs that are called before the call that selects the sources are composed the same way, and the providers of the host stay ahead of them.</summary>
	[Fact]
	public void PackVerbs_BeforeUseTextExtractTemplates_ComposesTheSameWay()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.AddPackA()
			.AddPackB()
			.UseTextExtractTemplates(static _ => { }, static options => options.Providers.Add(Covering("host", FIRST_COMMAND)));
		using ServiceProvider provider = Build(services);

		// Act
		string[] labels = LabelsOf(provider.GetRequiredService<ICliOutputParser>());

		// Assert
		Assert.Equal(["host", "a", "b"], labels);
	}

	/// <summary>A package that adds the type of another package does not add it twice.</summary>
	[Fact]
	public void PackVerbs_TwoPackagesAddingTheSameType_ComposeItOnce()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers()
			.UseTextExtractTemplates(static _ => { })
			.AddPackX()
			.AddPackY();
		using ServiceProvider provider = Build(services, log);

		// Act
		_ = Parse(provider.GetRequiredService<ICliOutputParser>(), UNKNOWN_COMMAND);

		// Assert
		Assert.Equal([AlphaTemplateProvider.LABEL, BetaTemplateProvider.LABEL], log);
	}

	/// <summary>One package whose verb is called on the builder of the default domain and of a keyed domain contributes its type once to each domain.</summary>
	[Fact]
	public void PackVerbs_OnePackageInTwoDomains_IsComposedOncePerDomain()
	{
		// Arrange
		ConcurrentQueue<string> log = new();
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddPackX();
		_ = services.AddNetTiller(serviceKey: LAB).AddPackX();
		using ServiceProvider provider = Build(services, log);

		// Act
		_ = Parse(ParserOf(provider, LAB), UNKNOWN_COMMAND);
		string[] inLab = [.. log];
		log.Clear();
		_ = Parse(ParserOf(provider, null), UNKNOWN_COMMAND);

		// Assert
		Assert.Equal([AlphaTemplateProvider.LABEL], inLab);
		Assert.Equal([AlphaTemplateProvider.LABEL], log);
		Assert.IsType<AlphaTemplateProvider>(provider.GetRequiredService<AlphaTemplateProvider>());
	}

	/// <summary>A package that adds a different provider for each domain its verb is called for gives each domain its own contribution, and a keyed contribution is invisible to the default domain.</summary>
	[Fact]
	public void PackVerbs_OnePackageInTwoDomains_GivesEachDomainItsOwnContribution()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddPerDomainPack();
		_ = services.AddNetTiller(serviceKey: LAB).AddPerDomainPack();
		_ = services.AddNetTiller(serviceKey: OTHER);
		using ServiceProvider provider = Build(services);
		ICliOutputParser inDefault = ParserOf(provider, null);
		ICliOutputParser inLab = ParserOf(provider, LAB);
		ICliOutputParser inOther = ParserOf(provider, OTHER);

		// Act & Assert
		Assert.Equal("default", LabelOf(Parse(inDefault, FIRST_COMMAND)));
		Assert.Equal(ParseStatus.TemplateNotFound, Parse(inDefault, SECOND_COMMAND).Status);
		Assert.Equal("default", LabelOf(Parse(inLab, FIRST_COMMAND)));
		Assert.Equal("lab", LabelOf(Parse(inLab, SECOND_COMMAND)));
		Assert.Equal("default", LabelOf(Parse(inOther, FIRST_COMMAND)));
		Assert.Equal(ParseStatus.TemplateNotFound, Parse(inOther, SECOND_COMMAND).Status);
	}

	/// <summary>A package whose verb is called on the builder of a keyed domain only is invisible to the default domain.</summary>
	[Fact]
	public void PackVerbs_KeyedDomainOnly_IsInvisibleToTheDefaultDomain()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: LAB).AddPackA();
		using ServiceProvider provider = Build(services);

		// Act
		ParseOutcome inLab = Parse(ParserOf(provider, LAB), FIRST_COMMAND);
		ParseOutcome inDefault = Parse(ParserOf(provider, null), FIRST_COMMAND);

		// Assert
		Assert.Equal("a", LabelOf(inLab));
		Assert.Equal(ParseStatus.TemplateNotFound, inDefault.Status);
	}
}
