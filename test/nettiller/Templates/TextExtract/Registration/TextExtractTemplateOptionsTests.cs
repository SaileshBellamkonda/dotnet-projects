// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of <see cref="TextExtractTemplateOptions"/>: the defaults and the shape of the options that <c>UseTextExtractTemplates</c> reads.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TextExtractTemplateOptionsTests
{
	/// <summary>A new instance has no directory, has the default timeout and holds no provider.</summary>
	[Fact]
	public void New_Defaults_SelectNoSource()
	{
		// Arrange & Act
		TextExtractTemplateOptions options = new();

		// Assert
		Assert.Null(options.TemplateDirectory);
		Assert.Null(options.MatchTimeout);
		Assert.NotNull(options.Providers);
		Assert.Empty(options.Providers);
		Assert.Equal(ExtractLimits.Default, options.Limits);
		Assert.False(options.StrictTypes);
	}

	/// <summary>Every setting can be changed, and the providers list takes entries in order.</summary>
	[Fact]
	public void Properties_Assigned_ReturnTheAssignedValues()
	{
		// Arrange
		TextExtractTemplateOptions options = new();
		EmptyTemplateProvider first = new();
		EmptyTemplateProvider second = new();

		// Act
		options.TemplateDirectory = "templates";
		options.MatchTimeout = TimeSpan.FromSeconds(3);
		options.Providers.Add(first);
		options.Providers.Add(second);
		options.Limits = ExtractLimits.Default with { MaxRecords = 7 };
		options.StrictTypes = true;

		// Assert
		Assert.Equal("templates", options.TemplateDirectory);
		Assert.Equal(TimeSpan.FromSeconds(3), options.MatchTimeout);
		Assert.Equal(7, options.Limits.MaxRecords);
		Assert.True(options.StrictTypes);
		ITextExtractTemplateProvider[] expected = [first, second];
		Assert.Equal(expected, options.Providers);
	}

	/// <summary>The providers list belongs to the instance: two instances never share it.</summary>
	[Fact]
	public void Providers_TwoInstances_AreIndependent()
	{
		// Arrange
		TextExtractTemplateOptions first = new();
		TextExtractTemplateOptions second = new();

		// Act
		first.Providers.Add(new EmptyTemplateProvider());

		// Assert
		Assert.Empty(second.Providers);
	}
}
