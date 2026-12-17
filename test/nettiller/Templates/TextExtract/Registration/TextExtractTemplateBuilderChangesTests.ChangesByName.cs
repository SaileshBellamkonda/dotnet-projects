// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

public sealed partial class TextExtractTemplateBuilderChangesTests
{
	/// <summary>
	/// Verifies what the builder hands over for a lookup by name: one entry for each source instance of the held packs that have a change, which holds for each name the change of the latest call, and a snapshot that later calls do not change.
	/// </summary>
	[Fact]
	public void ChangesByName_HoldTheLatestChangeOfEachNameForEachSourceInstance()
	{
		// Arrange
		CountingTemplateSource shared = Source(Catalog((PLATFORM, "show one", TEMPLATE)), new Dictionary<string, string> { [TEMPLATE] = Identified("base"), ["show_two"] = Identified("base") });
		CountingTemplateSource own = SourceOf();
		CountingTemplateSource untouched = SourceOf();
		TextExtractTemplateBuilder builder = NewBuilder();
		_ = builder
			.AddPack(OWNER, Pack("first-pack", shared, PLATFORM))
			.AddPack(OWNER, Pack("second-pack", shared, "beta_os"))
			.AddPack(OWNER, Pack("own-pack", own, "gamma_os"))
			.AddPack(OWNER, Pack("untouched-pack", untouched, "delta_os"))
			.UpdateTemplate(OWNER, "beta_os", TEMPLATE, _contentOne)
			.UpdateTemplate(OWNER, PLATFORM, TEMPLATE, _contentTwo)
			.RemoveTemplate(OWNER, "beta_os", "show_two")
			.UpdateTemplate(OWNER, "gamma_os", TEMPLATE, _contentOne);

		// Act
		IReadOnlyDictionary<ITemplateSource, PackChanges> byName = builder.ChangesByName;
		_ = builder.RemoveTemplate(OWNER, PLATFORM, TEMPLATE);

		// Assert
		Assert.Equal(2, byName.Count);
		Assert.True(byName[shared].TryGetContent(TEMPLATE, out string? content) && content == _contentTwo);
		Assert.True(byName[shared].IsRemoved("show_two"));
		Assert.True(byName[own].TryGetContent(TEMPLATE, out string? ownContent) && ownContent == _contentOne);
		Assert.False(byName.ContainsKey(untouched));
		Assert.True(builder.ChangesByName[shared].IsRemoved(TEMPLATE));
	}

	/// <summary>Verifies that a pack that is added again in a form that the engine cannot read, or without a source, keeps its changes and gives nothing to a lookup by name.</summary>
	/// <param name="format">The format of the variant of the pack that is added again.</param>
	/// <param name="withSource">Whether that variant has a source.</param>
	[Theory]
	[InlineData("acme-format", true)]
	[InlineData("textextract", false)]
	public void ChangesByName_OfAPackThatCanNoLongerBeRead_HoldNothing(string format, bool withSource)
	{
		// Arrange
		TextExtractTemplateBuilder builder = Run("add u1");
		_ = builder.AddPack(OWNER, new TemplatePack(PACK_ID, [PLATFORM], [new TemplateVariant(format, 1, withSource ? SourceOf() : null!)]));

		// Act
		IReadOnlyDictionary<ITemplateSource, PackChanges> byName = builder.ChangesByName;

		// Assert
		Assert.Empty(byName);
		Assert.Equal("one", ChangeOf(builder));
	}
}
