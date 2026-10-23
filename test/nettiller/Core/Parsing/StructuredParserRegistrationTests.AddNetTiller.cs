// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The part of <see cref="StructuredParserRegistrationTests"/> that runs through <c>AddNetTiller</c>: the chain of each credential domain is registered with the domain.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class StructuredParserRegistrationTests
{
	[Fact]
	public void AddNetTiller_RegistersTheChainOfTheDefaultDomainAsASingleton()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller(static options => options.Username = "u");
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

		// Act
		StructuredOutputParserChain first = provider.GetRequiredService<StructuredOutputParserChain>();
		StructuredOutputParserChain second = provider.GetRequiredService<StructuredOutputParserChain>();

		// Assert
		Assert.Same(first, second);
		Assert.Empty(first.Parsers);
	}

	[Fact]
	public void AddNetTiller_ParsersAddedAfterTheRegistration_AreInTheChain()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTiller(static options => options.Username = "u");
		_ = builder.AddStructuredOutputParser<TemplateParser>().UseOutputParser<CoveringCliParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Assert
		Assert.Equal(["template", "cli-output-parser"], Names(chain));
	}

	[Fact]
	public void AddNetTiller_KeyedDomain_RegistersItsOwnChain()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller(static options => options.Username = "u");
		INetTillerBuilder lab = services.AddNetTiller(static options => options.Username = "lab-user", LAB);
		_ = lab.AddStructuredOutputParser<LabParser>();
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

		// Act
		StructuredOutputParserChain labChain = provider.GetRequiredKeyedService<StructuredOutputParserChain>(LAB);
		StructuredOutputParserChain defaultChain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Assert
		Assert.Equal(["lab"], Names(labChain));
		Assert.Empty(defaultChain.Parsers);
		Assert.NotSame(labChain, defaultChain);
	}

	[Fact]
	public void AddNetTiller_AChainTheApplicationRegisteredFirst_IsKept()
	{
		// Arrange
		ServiceCollection services = [];
		StructuredOutputParserChain mine = new([new TemplateParser()]);
		services.AddSingleton(mine);
		_ = services.AddNetTiller(static options => options.Username = "u");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StructuredOutputParserChain resolved = provider.GetRequiredService<StructuredOutputParserChain>();

		// Assert
		Assert.Same(mine, resolved);
	}
}
