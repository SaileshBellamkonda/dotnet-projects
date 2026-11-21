// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Parsing;
using GoldBull.NetTiller.Templates.TextExtract.Providers;

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// Tests of what <c>UseTextExtractTemplates</c> checks and reads when it is called: a null builder, the template sources, the match timeout, the extraction limits and the strictness, and the entries of the providers list, and the options being read
/// once, immediately.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UseTextExtractTemplatesValidationTests
{
	private static INetTillerBuilder NewBuilder() => new ServiceCollection().AddNetTillerWithDefaultDrivers();

	/// <summary>A null builder is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void UseTextExtractTemplates_NullBuilder_ThrowsArgumentNullException()
	{
		// Arrange
		INetTillerBuilder builder = null!;

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => builder.UseTextExtractTemplates(static _ => { }));

		// Assert
		Assert.Equal("builder", exception.ParamName);
	}

	/// <summary>A null builder is rejected before the options callback runs.</summary>
	[Fact]
	public void UseTextExtractTemplates_NullBuilder_DoesNotInvokeTheCallback()
	{
		// Arrange
		INetTillerBuilder builder = null!;
		int calls = 0;

		// Act
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseTextExtractTemplates(static _ => { }, _ => calls++));

		// Assert
		Assert.Equal(0, calls);
	}

	/// <summary>Without a callback the call succeeds with the defaults and returns the builder it was given.</summary>
	[Fact]
	public void UseTextExtractTemplates_NoCallback_ReturnsTheSameBuilder()
	{
		// Arrange
		INetTillerBuilder builder = NewBuilder();

		// Act
		INetTillerBuilder returned = builder.UseTextExtractTemplates(static _ => { });

		// Assert
		Assert.Same(builder, returned);
	}

	/// <summary>With a callback the call returns the builder it was given, so that calls chain.</summary>
	[Fact]
	public void UseTextExtractTemplates_WithCallback_ReturnsTheSameBuilder()
	{
		// Arrange
		INetTillerBuilder builder = NewBuilder();

		// Act
		INetTillerBuilder returned = builder.UseTextExtractTemplates(static _ => { }, static options => options.MatchTimeout = TimeSpan.FromSeconds(5));

		// Assert
		Assert.Same(builder, returned);
	}

	/// <summary>A directory that is null, empty or blank counts as not set: it is no source, and it is not an error, so the call succeeds and the registered provider holds nothing.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("\t")]
	[InlineData("  \r\n ")]
	public void UseTextExtractTemplates_BlankDirectory_IsIgnoredAndLeavesNoSource(string? directory)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = builder.UseTextExtractTemplates(static _ => { }, options => options.TemplateDirectory = directory);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.IsNotType<DirectoryTemplateProvider>(resolved);
		Assert.Null(resolved.Find(ARISTA_PLATFORM, ARISTA_VERSION_COMMAND));
		Assert.False(resolved.GetTemplate(ARISTA_VERSION_TEMPLATE).Succeeded);
	}

	/// <summary>A null entry in the providers list is refused, and the message names the property.</summary>
	[Fact]
	public void UseTextExtractTemplates_NullProviderEntry_ThrowsInvalidOperationExceptionNamingProviders()
	{
		// Arrange
		INetTillerBuilder builder = NewBuilder();

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => builder.UseTextExtractTemplates(static _ => { }, options =>
		{
			options.Providers.Add(new EmptyTemplateProvider());
			options.Providers.Add(null!);
		}));

		// Assert
		Assert.Contains("Providers", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>A match timeout that the engine refuses is a configuration error, and the message names the property.</summary>
	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	[InlineData(int.MaxValue)]
	public void UseTextExtractTemplates_RefusedMatchTimeout_ThrowsInvalidOperationExceptionNamingMatchTimeout(int milliseconds)
	{
		// Arrange
		INetTillerBuilder builder = NewBuilder();

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => builder.UseTextExtractTemplates(static _ => { }, options => options.MatchTimeout = TimeSpan.FromMilliseconds(milliseconds)));

		// Assert
		Assert.Contains("MatchTimeout", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>The infinite timeout is not allowed, and the message names the property.</summary>
	[Fact]
	public void UseTextExtractTemplates_InfiniteMatchTimeout_ThrowsInvalidOperationExceptionNamingMatchTimeout()
	{
		// Arrange
		INetTillerBuilder builder = NewBuilder();

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => builder.UseTextExtractTemplates(static _ => { }, static options => options.MatchTimeout = Timeout.InfiniteTimeSpan));

		// Assert
		Assert.Contains("MatchTimeout", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>The smallest and the largest timeout that the engine accepts, and no timeout at all, are accepted.</summary>
	[Theory]
	[InlineData(1)]
	[InlineData(30_000)]
	[InlineData(int.MaxValue - 1)]
	public void UseTextExtractTemplates_AcceptedMatchTimeout_ReturnsTheBuilder(int milliseconds)
	{
		// Arrange
		INetTillerBuilder builder = NewBuilder();

		// Act
		INetTillerBuilder returned = builder.UseTextExtractTemplates(static _ => { }, options => options.MatchTimeout = TimeSpan.FromMilliseconds(milliseconds));

		// Assert
		Assert.Same(builder, returned);
	}

	/// <summary>A provider in the list is a source of its own: the call succeeds.</summary>
	[Fact]
	public void UseTextExtractTemplates_OnlyAProvider_ReturnsTheBuilder()
	{
		// Arrange
		INetTillerBuilder builder = NewBuilder();

		// Act
		INetTillerBuilder returned = builder.UseTextExtractTemplates(static _ => { }, static options => options.Providers.Add(new EmptyTemplateProvider()));

		// Assert
		Assert.Same(builder, returned);
	}

	/// <summary>A directory is a source of its own: the call succeeds although the directory is only checked later.</summary>
	[Fact]
	public void UseTextExtractTemplates_OnlyADirectory_ReturnsTheBuilder()
	{
		// Arrange
		INetTillerBuilder builder = NewBuilder();

		// Act
		INetTillerBuilder returned = builder.UseTextExtractTemplates(static _ => { }, static options => options.TemplateDirectory = "a-directory-that-is-only-checked-when-the-provider-is-created");

		// Assert
		Assert.Same(builder, returned);
	}

	/// <summary>The callback runs once, during the call, before any container exists, and never again when the services are resolved.</summary>
	[Fact]
	public void UseTextExtractTemplates_Callback_RunsOnceAndImmediately()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		int calls = 0;

		// Act
		_ = builder.UseTextExtractTemplates(static _ => { }, _ => calls++);
		int callsAfterTheCall = calls;
		using ServiceProvider provider = services.BuildServiceProvider();
		_ = provider.GetRequiredService<ICliOutputParser>();
		_ = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.Equal(1, callsAfterTheCall);
		Assert.Equal(1, calls);
	}

	/// <summary>The options are copied: changing the instance after the call has no effect on the registered providers.</summary>
	[Fact]
	public void UseTextExtractTemplates_OptionsChangedAfterTheCall_DoNotReachTheProvider()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		TextExtractTemplateOptions? captured = null;
		_ = builder.UseTextExtractTemplates(static _ => { }, options => captured = options);

		// Act
		EmptyTemplateProvider added = new();
		captured!.TemplateDirectory = Path.Combine(Path.GetTempPath(), "nettiller-templates-that-do-not-exist");
		captured.Providers.Add(added);
		captured.MatchTimeout = TimeSpan.Zero;
		using ServiceProvider provider = services.BuildServiceProvider();
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.NotSame(added, resolved);
		Assert.IsNotType<DirectoryTemplateProvider>(resolved);
		Assert.IsNotType<CompositeTemplateProvider>(resolved);
		Assert.True(HoldsNothing(resolved));
	}

	/// <summary>The providers list is copied too: entries added or removed after the call do not change the registered providers.</summary>
	[Fact]
	public void UseTextExtractTemplates_ProviderRemovedAfterTheCall_IsStillUsed()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		EmptyTemplateProvider mine = new();
		TextExtractTemplateOptions? captured = null;
		_ = builder.UseTextExtractTemplates(static _ => { }, options =>
		{
			captured = options;
			options.Providers.Add(mine);
		});

		// Act
		captured!.Providers.Clear();
		using ServiceProvider provider = services.BuildServiceProvider();
		ITextExtractTemplateProvider resolved = provider.GetRequiredService<ITextExtractTemplateProvider>();

		// Assert
		Assert.Same(mine, resolved);
	}

	private static void UseInterfaces(INetTillerBuilder builder, Action<TextExtractTemplateOptions> configure) =>
		_ = builder.UseTextExtractTemplates(static _ => { }, options =>
		{
			options.Providers.Add(InMemoryTemplates.Provider());
			configure(options);
		});

	private static ParseOutcome ParseInterfaces(ICliOutputParser parser) => parser.TryParse(ParsingTemplates.PLATFORM, "show interfaces", ParsingTemplates.INTERFACES_OUTPUT);

	private static void OneRecordAtMost(TextExtractTemplateOptions options) => options.Limits = ExtractLimits.Default with { MaxRecords = 1 };

	/// <summary>Limits that are null are a configuration error, and the message names the property.</summary>
	[Fact]
	public void UseTextExtractTemplates_NullLimits_ThrowsInvalidOperationExceptionNamingLimits()
	{
		// Arrange
		INetTillerBuilder builder = NewBuilder();

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => builder.UseTextExtractTemplates(static _ => { }, static options => options.Limits = null!));

		// Assert
		Assert.Contains("TextExtractTemplateOptions.Limits", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>A limit of zero or less is refused by the call and not at the first command, and the message names the limit.</summary>
	/// <param name="input">The input limit.</param>
	/// <param name="line">The line limit.</param>
	/// <param name="records">The record limit.</param>
	/// <param name="named">The property that the message names.</param>
	[Theory]
	[InlineData(0, 1, 1, "TextExtractTemplateOptions.Limits.MaxInputChars")]
	[InlineData(1, 0, 1, "TextExtractTemplateOptions.Limits.MaxLineChars")]
	[InlineData(1, 1, 0, "TextExtractTemplateOptions.Limits.MaxRecords")]
	[InlineData(1, 1, -3, "TextExtractTemplateOptions.Limits.MaxRecords")]
	public void UseTextExtractTemplates_LimitOfZeroOrLess_ThrowsInvalidOperationExceptionNamingTheLimit(int input, int line, int records, string named)
	{
		// Arrange
		INetTillerBuilder builder = NewBuilder();
		ExtractLimits limits = new() { MaxInputChars = input, MaxLineChars = line, MaxRecords = records };

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => builder.UseTextExtractTemplates(static _ => { }, options => options.Limits = limits));

		// Assert
		Assert.Contains(named, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>The limits and the strictness of the call reach the parser of the container.</summary>
	[Fact]
	public void UseTextExtractTemplates_LimitsAndStrictTypes_ReachTheParserOfTheContainer()
	{
		// Arrange
		ServiceCollection limited = [];
		UseInterfaces(limited.AddNetTillerWithDefaultDrivers(), OneRecordAtMost);
		ServiceCollection strict = [];
		_ = strict.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }, static options =>
		{
			options.Providers.Add(TypedTemplates.SingleTypeProvider("int"));
			options.StrictTypes = true;
		});
		using ServiceProvider limitedProvider = limited.BuildServiceProvider();
		using ServiceProvider strictProvider = strict.BuildServiceProvider();

		// Act
		ParseOutcome overTheLimit = ParseInterfaces(limitedProvider.GetRequiredService<ICliOutputParser>());
		ParseOutcome invalidType = strictProvider.GetRequiredService<ICliOutputParser>().TryParse(TypedTemplates.PLATFORM, "show one", "row zzqx\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, overTheLimit.Status);
		Assert.Contains("TX1004", overTheLimit.Error, StringComparison.Ordinal);
		Assert.Equal(ParseStatus.Failed, invalidType.Status);
		Assert.Contains("TX1102", invalidType.Error, StringComparison.Ordinal);
	}

	/// <summary>A later call replaces the limits of an earlier one as it replaces the sources, also back to the defaults.</summary>
	/// <param name="firstLimited">Whether the first call limits the records.</param>
	/// <param name="secondLimited">Whether the second call limits the records.</param>
	/// <param name="expected">The status that the parser of the container gives.</param>
	[Theory]
	[InlineData(true, false, ParseStatus.Parsed)]
	[InlineData(false, true, ParseStatus.Failed)]
	public void UseTextExtractTemplates_LaterCall_ReplacesTheLimits(bool firstLimited, bool secondLimited, ParseStatus expected)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		UseInterfaces(builder, firstLimited ? OneRecordAtMost : static _ => { });
		UseInterfaces(builder, secondLimited ? OneRecordAtMost : static _ => { });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ParseOutcome outcome = ParseInterfaces(provider.GetRequiredService<ICliOutputParser>());

		// Assert
		Assert.Equal(expected, outcome.Status);
	}

	/// <summary>A call that is refused for its limits leaves the limits of the earlier call.</summary>
	[Fact]
	public void UseTextExtractTemplates_RefusedLaterCall_KeepsTheLimitsOfTheEarlierCall()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		UseInterfaces(builder, OneRecordAtMost);

		// Act
		_ = Assert.Throws<InvalidOperationException>(() => UseInterfaces(builder, static options => options.Limits = ExtractLimits.Default with { MaxRecords = 0 }));
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = ParseInterfaces(provider.GetRequiredService<ICliOutputParser>());

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Contains("TX1004", outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>The limits and the strictness are read once, during the call: changing the options instance afterwards has no effect on the parser.</summary>
	[Fact]
	public void UseTextExtractTemplates_LimitsChangedAfterTheCall_DoNotReachTheParser()
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		TextExtractTemplateOptions? captured = null;
		UseInterfaces(builder, options => captured = options);

		// Act
		OneRecordAtMost(captured!);
		using ServiceProvider provider = services.BuildServiceProvider();
		ParseOutcome outcome = ParseInterfaces(provider.GetRequiredService<ICliOutputParser>());

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
	}

	/// <summary>The parser of a credential domain with a provider of its own applies the limits of the call too, whether the provider is added before the call or after it.</summary>
	/// <param name="providerFirst">Whether the provider of the domain is added before the call.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void UseTextExtractTemplates_KeyedDomain_ItsParserAppliesTheLimits(bool providerFirst)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: "lab");
		if (providerFirst)
		{
			_ = lab.AddTemplateProvider(InMemoryTemplates.Provider());
		}

		_ = builder.UseTextExtractTemplates(static _ => { }, OneRecordAtMost);
		if (!providerFirst)
		{
			_ = lab.AddTemplateProvider(InMemoryTemplates.Provider());
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ICliOutputParser parser = provider.GetRequiredKeyedService<ICliOutputParser>("lab");
		ParseOutcome outcome = ParseInterfaces(parser);

		// Assert
		Assert.IsType<TextExtractCliOutputParser>(parser);
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Contains("TX1004", outcome.Error, StringComparison.Ordinal);
	}
}
