// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Core;

public sealed partial class TemplateEngineRegistrationTests
{
	/// <summary>
	/// Verifies that a platform that two engines of one credential domain list is reported once, as information with fixed text on the template-engine seam with the platform as the key, under the owner of the core, whichever
	/// engine is registered second, that platforms are compared ignoring case, that the key is the spelling of the engine that registered second, and that it is information and never a problem.
	/// </summary>
	/// <param name="alphaFirst">Whether the engine that lists <c>Other_OS</c> is registered before the one that lists <c>other_os</c>.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddTo_WhenAnotherEngineListsTheSamePlatform_ReportsInformationForEachSharedPlatform_WhicheverIsRegisteredSecond(bool alphaFirst)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TemplateEngineRegistration alpha = EngineOf("alpha-format", ["alpha_os", "shared_os", "Other_OS"], new NamedParser("alpha"));
		TemplateEngineRegistration beta = EngineOf("beta-format", ["SHARED_OS", "beta_os", "other_os"], new NamedParser("beta"));

		// Act
		(alphaFirst ? alpha : beta).AddTo(BuilderOf(services, null, alphaFirst ? "alpha-format" : "beta-format"), []);
		(alphaFirst ? beta : alpha).AddTo(BuilderOf(services, null, alphaFirst ? "beta-format" : "alpha-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		string[] keys = alphaFirst ? ["SHARED_OS", "other_os"] : ["Other_OS", "shared_os"];
		Assert.Equal(
			[.. keys.Select(static key => new FeatureFinding("template-engine", key, null, FeatureSeverity.Information, CLAIMED_TWICE, "GoldBull.NetTiller.Core"))],
			catalog.Findings.OrderBy(static finding => finding.Key, StringComparer.Ordinal));
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that a platform that a registration lists twice, in two spellings, is reported once, and that a platform that is blank or missing is not reported.
	/// </summary>
	[Fact]
	public void AddTo_WithRepeatedBlankAndMissingPlatforms_ReportsEachSharedPlatformOnce()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("alpha-format", ["shared_os", "", " ", null!], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);

		// Act
		EngineOf("beta-format", ["shared_os", "SHARED_OS", "", " ", null!], new NamedParser("beta")).AddTo(BuilderOf(services, null, "beta-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal("shared_os", Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings).Key);
	}

	/// <summary>
	/// Verifies that an engine that registers itself again is not another engine: the same format and the same owner report nothing, whatever the spelling of the format, while the same format of another owner and the same
	/// owner with another format are other engines.
	/// </summary>
	/// <param name="format">The format of the second registration.</param>
	/// <param name="owner">The owner of the second registration.</param>
	/// <param name="reported">Whether the second registration is another engine, so that the shared platform is reported.</param>
	[Theory]
	[InlineData("alpha-format", OWNER, false)]
	[InlineData("ALPHA-FORMAT", OWNER, false)]
	[InlineData("alpha-format", "Contoso.Other", true)]
	[InlineData("beta-format", OWNER, true)]
	public void AddTo_WhenTheSecondRegistrationIsTheSameEngine_ReportsNothing(string format, string owner, bool reported)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("alpha-format", ["shared_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);

		// Act
		new TemplateEngineRegistration(format, ["shared_os"], owner, static _ => new NamedParser("second")).AddTo(BuilderOf(services, null, format), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(reported ? 1 : 0, provider.GetRequiredService<FeatureCatalog>().Findings.Count(static finding => finding.Text == CLAIMED_TWICE));
	}

	/// <summary>
	/// Verifies that the engines of a keyed credential domain are compared with the engines of that domain only: an engine of the default domain and an engine of a keyed domain that list one platform are not reported, because the keyed
	/// domain answers its own platforms on purpose, while two engines of the same keyed domain are, and the finding carries the domain.
	/// </summary>
	[Fact]
	public void AddTo_ForAKeyedDomain_ComparesWithTheEnginesOfThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("alpha-format", ["shared_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);
		EngineOf("beta-format", ["shared_os"], new NamedParser("beta")).AddTo(BuilderOf(services, LAB, "beta-format"), []);
		EngineOf("delta-format", ["shared_os"], new NamedParser("delta")).AddTo(BuilderOf(services, "other", "delta-format"), []);

		// Act
		int beforeTheSecondEngineOfTheKeyedDomain = services.BuildServiceProvider().GetRequiredService<FeatureCatalog>().Findings.Count;
		EngineOf("gamma-format", ["shared_os"], new NamedParser("gamma")).AddTo(BuilderOf(services, LAB, "gamma-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(0, beforeTheSecondEngineOfTheKeyedDomain);
		Assert.Equal(new FeatureFinding("template-engine", "shared_os", LAB, FeatureSeverity.Information, CLAIMED_TWICE, "GoldBull.NetTiller.Core"), Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings));
	}

	/// <summary>
	/// Verifies that the key of the information follows the name grammar, as the keys of every finding do: characters outside it become underscores and a key is cut to 64 characters, so that an engine can list any platform text.
	/// </summary>
	[Fact]
	public void AddTo_WithPlatformsOutsideTheNameGrammar_ReportsWithAValidKey()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		string[] platforms = ["acme os", new string('p', 70)];
		EngineOf("alpha-format", platforms, new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);

		// Act
		EngineOf("beta-format", platforms, new NamedParser("beta")).AddTo(BuilderOf(services, null, "beta-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["acme_os", new string('p', 64)], provider.GetRequiredService<FeatureCatalog>().Findings.Select(static finding => finding.Key).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that a registration that is refused because of a pack reports nothing about its platforms: the checks come before anything is recorded.
	/// </summary>
	[Fact]
	public void AddTo_WithAPackThatIsRefused_ReportsNoSharedPlatform()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("alpha-format", ["shared_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);

		// Act
		Action refused = () => EngineOf("beta-format", ["shared_os"], new NamedParser("beta")).AddTo(BuilderOf(services, null, "beta-format"), [null!]);
		_ = Assert.Throws<ArgumentNullException>(refused);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
	}

	/// <summary>
	/// Verifies that a missing builder, pack list or pack is refused with the name of the parameter.
	/// </summary>
	/// <param name="parameter">The parameter that is missing.</param>
	[Theory]
	[InlineData("builder")]
	[InlineData("packs")]
	[InlineData("pack")]
	public void AddTo_WithAMissingArgument_IsRefusedByTheNameOfTheParameter(string parameter)
	{
		// Arrange
		ServiceCollection services = [];
		TemplateEngineRegistration engine = EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha"));
		TestTemplatesBuilder builder = BuilderOf(services, null, "alpha-format");
		Action call = parameter switch
		{
			"builder" => () => engine.AddTo(null!, []),
			"packs" => () => engine.AddTo(builder, null!),
			_ => () => engine.AddTo(builder, [null!]),
		};

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(call);

		// Assert
		Assert.Equal(parameter, failure.ParamName);
	}
}
