// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.LogMgmt;

/// <summary>
/// Proves the defaults of <see cref="GrpcLogApiOptions"/>, that the one-argument constructor of <see cref="GrpcLogApi"/> still works, that the service is built by the activator with and without options, and that a bound
/// that is out of range is refused.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class GrpcLogApiOptionsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Options_HaveTheDocumentedDefaults()
	{
		GrpcLogApiOptions options = new();

		Assert.Equal("LogMgmt:Grpc", GrpcLogApiOptions.SECTION_NAME);
		Assert.Equal(32768, options.MaximumMessageLength);
		Assert.Equal(65536, options.MaximumExceptionLength);
		Assert.Equal(64, options.MaximumPropertyCount);
		Assert.Equal(128, options.MaximumPropertyKeyLength);
		Assert.Equal(4096, options.MaximumPropertyValueLength);
		Assert.Equal(1, options.TimestampMonthsBack);
		Assert.Equal(3, options.TimestampMonthsAhead);
		Assert.False(options.AllowAnonymous);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Constructor_WithTheRepositoryOnly_StillWorks()
	{
		RecordingLogRepository repository = new();
		GrpcLogApi api = new(repository);

		_ = await api.Write(WireLogEntryFactory.Valid(), new StubServerCallContext(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		_ = Assert.Single(repository.Singles);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ActivatorUtilities_WithoutOptionsInTheProvider_CreatesTheService()
	{
		using ServiceProvider provider = new ServiceCollection().AddSingleton<ILogRepository>(new RecordingLogRepository()).BuildServiceProvider();

		GrpcLogApi api = ActivatorUtilities.CreateInstance<GrpcLogApi>(provider);

		Assert.NotNull(api);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ActivatorUtilities_WithOptionsInTheProvider_CreatesTheService()
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddSingleton<ILogRepository>(new RecordingLogRepository())
			.AddSingleton(TimeProvider.System)
			.AddOptions<GrpcLogApiOptions>().Configure(options => options.MaximumMessageLength = 10).Services
			.BuildServiceProvider();

		GrpcLogApi api = ActivatorUtilities.CreateInstance<GrpcLogApi>(provider);

		Assert.NotNull(api);
	}

	[Theory]
	[InlineData("MaximumMessageLength", 0)]
	[InlineData("MaximumExceptionLength", -1)]
	[InlineData("MaximumPropertyCount", 0)]
	[InlineData("MaximumPropertyKeyLength", -5)]
	[InlineData("MaximumPropertyValueLength", 0)]
	[InlineData("TimestampMonthsBack", -1)]
	[InlineData("TimestampMonthsAhead", -1)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_WithABoundOutOfRange_Throws(string property, int value)
	{
		ArgumentNullException.ThrowIfNull(property);
		GrpcLogApiOptions options = new();
		typeof(GrpcLogApiOptions).GetProperty(property)!.SetValue(options, property.StartsWith("TimestampMonths", StringComparison.Ordinal) ? (int?)value : value);

		_ = Assert.Throws<ArgumentOutOfRangeException>(() => new GrpcLogApi(new RecordingLogRepository(), Options.Create(options)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_WithNullMonthCounts_IsAccepted()
	{
		GrpcLogApiOptions options = new() { TimestampMonthsBack = null, TimestampMonthsAhead = null };

		_ = new GrpcLogApi(new RecordingLogRepository(), Options.Create(options));
	}
}
