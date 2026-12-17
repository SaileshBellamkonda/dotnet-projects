// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;
using static GoldBull.NetTiller.Templates.TextExtract.Registration.TemplateProviderHosts;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

public sealed partial class TemplateProviderDomainTests
{
	#region A keyed engine and a keyed provider of one domain

	// The fixed text of the problem of a credential domain whose parser a keyed template provider and a keyed template engine both want to supply, written out here so that a change of the wording is a deliberate change of this test.
	private const string PARSER_TAKEN = "The credential domain has a template provider and a template engine of its own, and only one of them can supply its output parser, so the other one is never asked. Use one of them for the credential domain, or choose its output parser with UseOutputParser.";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string TEXTEXTRACT_OWNER = "GoldBull.NetTiller.Templates.TextExtract";

	/// <summary>
	/// A keyed engine and a keyed provider of one credential domain are not both asked: whichever registered the keyed parser first would silently hide the other. The second verb to run records a problem with fixed text, with the
	/// credential domain as the key, in either order: the verb of the provider records it under the owner of TextExtract, the engine under the owner of the core.
	/// </summary>
	/// <param name="engineFirst">Whether the keyed engine is registered before the keyed provider.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddTemplateProvider_AndAKeyedEngineOfOneDomain_AreAProblemThatNamesTheDomain_InEitherOrder(bool engineFirst)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB);
		if (engineFirst)
		{
			_ = lab.UseCustomEngineTemplates("custom-format", "custom_os").AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		}
		else
		{
			_ = lab.AddTemplateProvider(Covering("lab", FIRST_COMMAND)).UseCustomEngineTemplates("custom-format", "custom_os");
		}

		// Act
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal(
			new FeatureFinding("template-engine", LAB, LAB, FeatureSeverity.Problem, PARSER_TAKEN, engineFirst ? TEXTEXTRACT_OWNER : CORE_OWNER),
			Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems));
	}

	/// <summary>
	/// A keyed engine (E), a keyed provider (P) and a parser that the host chose for the domain with <c>UseOutputParser</c> (U), in every order of the calls that is worth distinguishing: without U the second verb records the problem and it stays open;
	/// with U before, between or after the verbs the parser of the host is the parser of the domain and no problem is left open, because U after both verbs settles the problem that they wrote.
	/// </summary>
	/// <param name="order">The calls in order: E for the engine, P for the provider, U for the parser of the host.</param>
	[Theory]
	[InlineData("EP")]
	[InlineData("PE")]
	[InlineData("UEP")]
	[InlineData("UPE")]
	[InlineData("EUP")]
	[InlineData("PUE")]
	[InlineData("EPU")]
	[InlineData("PEU")]
	public void KeyedEngineKeyedProviderAndHostParser_InAnyOrder_LeaveTheProblemOpenOnlyWhenTheHostChoseNoParser(string order)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(order);
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB);
		foreach (char step in order)
		{
			_ = step switch
			{
				'E' => lab.UseCustomEngineTemplates("custom-format", "custom_os"),
				'P' => lab.AddTemplateProvider(Covering("lab", FIRST_COMMAND)),
				_ => lab.UseOutputParser<ReplacementCliOutputParser>(),
			};
		}

		// Act
		using ServiceProvider provider = Build(services);

		// Assert
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		if (order.Contains('U', StringComparison.Ordinal))
		{
			Assert.Empty(catalog.OpenProblems);
			_ = Assert.IsType<ReplacementCliOutputParser>(provider.GetRequiredKeyedService<ICliOutputParser>(LAB));
		}
		else
		{
			FeatureFinding open = Assert.Single(catalog.OpenProblems);
			Assert.Equal((LAB, PARSER_TAKEN), (open.Domain, open.Text));
		}
	}

	/// <summary>
	/// Verifies that the settling of the problem by the parser of the host touches that problem only: a problem of another domain with the same text, and a problem of the same domain and seam with another text, stay open.
	/// </summary>
	[Fact]
	public void UseOutputParser_KeyedBuilder_SettlesTheConflictOfItsDomainOnly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB).UseCustomEngineTemplates("custom-format", "custom_os").AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		_ = services.AddNetTiller(serviceKey: OTHER).UseCustomEngineTemplates("other-format", "other_os").AddTemplateProvider(Covering("other", FIRST_COMMAND));
		_ = lab.RecordFinding("template-engine", LAB, FeatureSeverity.Problem, "Another problem of the same domain on the same seam.", "Contoso.Engine");

		// Act
		_ = lab.UseOutputParser<ReplacementCliOutputParser>();
		using ServiceProvider provider = Build(services);

		// Assert
		FeatureFinding[] open = [.. provider.GetRequiredService<FeatureCatalog>().OpenProblems.OrderBy(static finding => finding.Domain, StringComparer.Ordinal)];
		Assert.Equal([(LAB, "Another problem of the same domain on the same seam."), (OTHER, PARSER_TAKEN)], open.Select(static finding => (finding.Domain!, finding.Text)));
	}

	/// <summary>
	/// A keyed engine of a domain whose name differs only in case is another domain: the keyed provider of <c>lab</c> after the keyed engine of <c>Lab</c> is no conflict, and a keyed parser that was registered by factory for <c>lab</c> is not the
	/// router of the engine of <c>Lab</c>.
	/// </summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_ComparesTheNameOfTheDomainExactly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: "Lab").UseCustomEngineTemplates("custom-format", "custom_os");
		services.TryAddKeyedSingleton<ICliOutputParser>(LAB, static (_, _) => new ReplacementCliOutputParser());

		// Act
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	/// <summary>The first provider of a domain is found by the name of the domain exactly: a provider that was added for <c>Lab</c> does not make the first provider of <c>lab</c> a later one, so its conflict with the keyed engine of <c>lab</c> is reported.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_TheFirstProviderOfADomainIsFoundByTheExactName()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: LAB).UseCustomEngineTemplates("custom-format", "custom_os");
		_ = services.AddNetTiller(serviceKey: "Lab").AddTemplateProvider(Covering("upper", FIRST_COMMAND));

		// Act
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal(LAB, Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems).Domain);
	}

	/// <summary>A keyed parser of another domain whose name differs only in case is not the parser of this domain: the host parser of <c>Lab</c>, registered last, does not hide the router of the keyed engine of <c>lab</c> from the provider of <c>lab</c>, so the conflict of <c>lab</c> is reported.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_JudgesTheKeyedParserOfItsOwnDomainOnly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: LAB).UseCustomEngineTemplates("custom-format", "custom_os");
		_ = services.AddNetTiller(serviceKey: "Lab").UseOutputParser<ReplacementCliOutputParser>();

		// Act
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal(LAB, Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems).Domain);
	}

	/// <summary>The keyed parser that is in force is the last one registered: a host that registered its parser by type after the router of the engine has chosen the parser of the domain, so the provider that follows is no conflict.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_JudgesTheLastRegisteredKeyedParser()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB).UseCustomEngineTemplates("custom-format", "custom_os");
		services.AddKeyedSingleton<ICliOutputParser, ReplacementCliOutputParser>(LAB);

		// Act
		_ = lab.AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	/// <summary>Several keyed providers of one domain after the keyed engine record the problem once: the first provider of the domain finds the conflict, and the providers after it would only repeat it.</summary>
	[Fact]
	public void AddTemplateProvider_SeveralKeyedProvidersAfterAKeyedEngine_RecordTheProblemOnce()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: LAB).UseCustomEngineTemplates("custom-format", "custom_os").AddTemplateProvider(Covering("lab", FIRST_COMMAND)).AddTemplateProvider(Covering("lab-two", FIRST_COMMAND)).AddTemplateProvider<AlphaTemplateProvider>();

		// Act
		using ServiceProvider provider = Build(services, new ConcurrentQueue<string>());

		// Assert
		_ = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	/// <summary>The problem names the credential domain with the key of its finding: a name outside the name grammar is held to it, in either order, so that the record helper never refuses the finding.</summary>
	/// <param name="engineFirst">Whether the keyed engine is registered before the keyed provider.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddTemplateProvider_AndAKeyedEngineOfADomainWhoseNameIsOutsideTheNameGrammar_RecordTheProblemWithAValidKey(bool engineFirst)
	{
		// Arrange
		const string DOMAIN = "lab domain!";
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		INetTillerBuilder keyed = services.AddNetTiller(serviceKey: DOMAIN);
		if (engineFirst)
		{
			_ = keyed.UseCustomEngineTemplates("custom-format", "custom_os").AddTemplateProvider(Covering("lab", FIRST_COMMAND));
		}
		else
		{
			_ = keyed.AddTemplateProvider(Covering("lab", FIRST_COMMAND)).UseCustomEngineTemplates("custom-format", "custom_os");
		}

		// Act
		using ServiceProvider provider = Build(services);

		// Assert
		FeatureFinding problem = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Equal(("lab_domain_", DOMAIN), (problem.Key, problem.Domain));
	}

	/// <summary>A keyed provider beside the engine of the default domain, which is the usual composition, is no conflict: the keyed parser belongs to the provider and the engine of the container serves the other platforms.</summary>
	[Fact]
	public void AddTemplateProvider_KeyedBuilder_WithTheEngineOfTheDefaultDomainOnly_IsNoProblem()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { });
		_ = services.AddNetTiller(serviceKey: LAB).AddTemplateProvider(Covering("lab", FIRST_COMMAND)).AddTemplateProvider(Covering("lab-two", FIRST_COMMAND));

		// Act
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		_ = Assert.IsType<TextExtractCliOutputParser>(provider.GetRequiredKeyedService<ICliOutputParser>(LAB));
	}

	#endregion
}
