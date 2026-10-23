// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;
using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of the file transcript sink as a default group of NetTiller.Core: the first <c>AddNetTiller</c> of a collection adds it for each credential domain and the catalog lists it, <c>AddFileTranscriptSink</c> and
/// <c>RemoveFileTranscriptSink</c> bring it back and take it away for the domain of their builder, <c>RemoveDefaults</c> removes it, and a removal while <see cref="NetTillerOptions.SessionLogDirectory"/> is set is a
/// problem of the validation of the options.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileTranscriptSinkGroupTests : IDisposable
{
	private const string FILE_SINK = "file-transcript-sink";

	private const string REMOVED_TEXT = "SessionLogDirectory is set, but the file transcript sink was removed, so no transcript would be written. Add the sink with AddFileTranscriptSink, or leave SessionLogDirectory unset.";

	private const string LAB = "lab";

	private readonly ManualTimeProvider _time = new();

	private readonly TempDirectory _temp = new();

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		_temp.Dispose();
	}

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = TestSessions.PASSWORD;
		options.Port = 22;
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private ISessionTranscriptSink? Resolve(ServiceProvider provider, string? key = null, string? directory = null)
	{
		NetTillerOptions options = new() { SessionCloseTimeout = TimeSpan.FromSeconds(10), SessionLogDirectory = directory };
		return TranscriptSinkServices.Resolve(provider, key, options, _time, logger: null);
	}

	private static ISessionTranscriptSink[] MembersOf(ISessionTranscriptSink? sink) => [.. Assert.IsType<CompositeSessionTranscriptSink>(sink).Members];

	private static FeatureRecord[] FileSinkRecords(IEnumerable<FeatureRecord> records) => [.. records.Where(static record => record.Seam == FeatureSeams.TRANSCRIPT_SINK && record.Key == FILE_SINK)];

	private static FeatureRecord Added(string? domain) => new(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, FeatureAction.Added, FeatureScope.Domain, domain, FeatureOwners.CORE);

	private static FeatureRecord Removed(string? domain) => new(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, FeatureAction.Removed, FeatureScope.Domain, domain, FeatureOwners.CORE);

	private static NetTillerOptions OptionsOf(ServiceProvider provider, string? key = null) =>
		key is null ? provider.GetRequiredService<IOptions<NetTillerOptions>>().Value : provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(key);

	#region The default group

	/// <summary>
	/// Verifies that the first <c>AddNetTiller</c> adds the file transcript sink for the default domain, that the catalog lists it under the owner of NetTiller.Core without a finding, and that it needs no directory to be listed.
	/// </summary>
	[Fact]
	public void AddNetTiller_OnAnEmptyCollection_ListsTheFileTranscriptSinkForTheDefaultDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal([Added(null)], FileSinkRecords(catalog.Effective));
		Assert.True(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, null));
		Assert.False(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, LAB));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Seam == FeatureSeams.TRANSCRIPT_SINK);
	}

	/// <summary>
	/// Verifies that each credential domain gets its own file transcript sink from the first <c>AddNetTiller</c> that names it, and that a repeated call adds none again.
	/// </summary>
	[Fact]
	public void AddNetTiller_ForTheDefaultDomainAndAKey_AddsOneSinkForEachDomainAndNeverAgain()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain, LAB).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain);
		_ = services.AddNetTiller(Domain, LAB);
		ServiceProvider provider = Build(services);

		// Assert
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		Assert.Equal([Added(null), Added(LAB)], FileSinkRecords(catalog.History));
		Assert.True(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, LAB));
	}

	/// <summary>
	/// Verifies that the default group registers no sink with the container: the file sink is made from the options of the domain when the client of the domain is made, so a nothing-registered domain still resolves to
	/// no sink, and the client does what it always did.
	/// </summary>
	[Fact]
	public void Resolve_WithTheDefaultGroupAndNoOtherSink_GivesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act and Assert
		Assert.Empty(provider.GetServices<ISessionTranscriptSink>());
		Assert.Null(Resolve(provider));
		Assert.Null(Resolve(provider, directory: _temp.Path));
	}

	/// <summary>
	/// Verifies that the file sink of the group joins the sinks that were added, last, when the options name a directory, and that it is left out when the options name none.
	/// </summary>
	[Fact]
	public void Resolve_WithTheDefaultGroupAndAnotherSink_AddsTheFileSinkAsTheLastMemberWhenTheDirectoryIsSet()
	{
		// Arrange
		ServiceCollection services = new();
		MemorySessionTranscriptSink added = new(new MemoryTranscriptStore());
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(added));
		ServiceProvider provider = Build(services);

		// Act
		ISessionTranscriptSink[] members = MembersOf(Resolve(provider, directory: _temp.Path));

		// Assert
		Assert.Same(added, members[0]);
		_ = Assert.IsType<FileSessionTranscriptSink>(members[1]);
		Assert.Same(added, Resolve(provider));
	}

	#endregion

	#region The verbs

	/// <summary>
	/// Verifies that <c>RemoveFileTranscriptSink</c> on the default builder takes the sink away from the default domain only: the catalog no longer lists it there, the other sinks are alone for the default domain, and a
	/// keyed domain keeps its own.
	/// </summary>
	[Fact]
	public void RemoveFileTranscriptSink_OnTheDefaultBuilder_RemovesTheSinkOfTheDefaultDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		MemorySessionTranscriptSink added = new(new MemoryTranscriptStore());
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(added).RemoveFileTranscriptSink());
		_ = services.AddNetTiller(Domain, LAB).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.False(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, null));
		Assert.True(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, LAB));
		Assert.Equal([Added(null), Removed(null), Added(LAB)], FileSinkRecords(catalog.History));
		Assert.Same(added, Resolve(provider, directory: _temp.Path));
		Assert.Equal(2, MembersOf(Resolve(provider, LAB, _temp.Path)).Length);
	}

	/// <summary>
	/// Verifies that <c>RemoveFileTranscriptSink</c> on a keyed builder takes the sink away from that domain only.
	/// </summary>
	[Fact]
	public void RemoveFileTranscriptSink_OnAKeyedBuilder_RemovesTheSinkOfThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain, LAB).UseSshLikeProtocol().ConfigureObservability(static observability => observability.RemoveFileTranscriptSink());
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.True(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, null));
		Assert.False(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, LAB));
		Assert.Equal([Removed(LAB)], FileSinkRecords(catalog.History).Where(static record => record.Action == FeatureAction.Removed));
	}

	/// <summary>
	/// Verifies that the sink can be added back after its removal, and that the file sink is then a member again.
	/// </summary>
	[Fact]
	public void AddFileTranscriptSink_AfterItsRemoval_BringsTheSinkBack()
	{
		// Arrange
		ServiceCollection services = new();
		MemorySessionTranscriptSink added = new(new MemoryTranscriptStore());
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(added).RemoveFileTranscriptSink().AddFileTranscriptSink());
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		ISessionTranscriptSink[] members = MembersOf(Resolve(provider, directory: _temp.Path));

		// Assert
		Assert.True(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, null));
		Assert.Equal([Added(null), Removed(null), Added(null)], FileSinkRecords(catalog.History));
		_ = Assert.IsType<FileSessionTranscriptSink>(members[1]);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that adding a sink that is in force changes nothing and says nothing, and that removing a sink that is gone is information and not a problem.
	/// </summary>
	[Fact]
	public void FileTranscriptSinkVerbs_WhenThereIsNothingToDo_AreQuiet()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol().ConfigureObservability(static observability => observability.AddFileTranscriptSink().AddFileTranscriptSink());
		ServiceProvider provider = Build(services);
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		int recordsAfterAdds = FileSinkRecords(catalog.History).Length;
		INetTillerBuilder builder = new NetTillerBuilder(services, null);
		_ = builder.ConfigureObservability(static observability => observability.RemoveFileTranscriptSink().RemoveFileTranscriptSink());

		// Assert
		Assert.Equal(1, recordsAfterAdds);
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		FeatureFinding nothing = Assert.Single(catalog.Findings, static finding => finding.Seam == FeatureSeams.TRANSCRIPT_SINK);
		Assert.Equal(FeatureSeverity.Information, nothing.Severity);
		Assert.Equal(FILE_SINK, nothing.Key);
		Assert.Equal(FeatureOperations.NOTHING_TO_REMOVE, nothing.Text);
	}

	/// <summary>
	/// Verifies that the removal of a sink that a host registered by type does not touch the file sink of the group, and the other way round: they are different sinks with different keys.
	/// </summary>
	[Fact]
	public void RemoveTranscriptSink_OfTheFileSinkType_LeavesTheFileTranscriptSinkOfTheGroup()
	{
		// Arrange
		ServiceCollection services = new();
		FileSessionTranscriptSink own = new(new SessionTranscriptFileOptions { Directory = _temp.Combine("own") }, _time);
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol().ConfigureObservability(observability => observability.AddTranscriptSink(own).RemoveTranscriptSink(own));
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.True(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, null));
		Assert.Empty(provider.GetServices<ISessionTranscriptSink>());
	}

	/// <summary>
	/// Verifies that both verbs refuse a missing builder and return the builder they were called on, for chaining.
	/// </summary>
	[Fact]
	public void FileTranscriptSinkVerbs_RefuseANullBuilderAndChain()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTiller();
		IObservabilityBuilder? captured = null;

		// Act
		_ = builder.ConfigureObservability(observability => captured = observability);

		// Assert
		Assert.Throws<ArgumentNullException>(static () => TelemetryBuilderExtensions.AddFileTranscriptSink(null!));
		Assert.Throws<ArgumentNullException>(static () => TelemetryBuilderExtensions.RemoveFileTranscriptSink(null!));
		IObservabilityBuilder observability = Assert.IsAssignableFrom<IObservabilityBuilder>(captured);
		Assert.Same(observability, observability.AddFileTranscriptSink());
		Assert.Same(observability, observability.RemoveFileTranscriptSink());
	}

	#endregion

	#region Removal while the directory is set

	/// <summary>
	/// Verifies that a removal of the sink while the options name a directory is a problem of the validation of the options of that domain, with fixed text, and that the client of the domain is not made.
	/// </summary>
	[Fact]
	public void RemoveFileTranscriptSink_WhileTheDirectoryIsSet_FailsTheValidationOfTheDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(options =>
		{
			Domain(options);
			options.SessionLogDirectory = _temp.Path;
		}).UseSshLikeProtocol().ConfigureObservability(static observability => observability.RemoveFileTranscriptSink());
		ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => OptionsOf(provider));
		OptionsValidationException client = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<INetTillerClient>());

		// Assert
		Assert.Equal(REMOVED_TEXT, Assert.Single(failure.Failures));
		Assert.Equal(REMOVED_TEXT, Assert.Single(client.Failures));
	}

	/// <summary>
	/// Verifies that the failure of a keyed domain names the domain, and that the default domain, which kept its sink, validates.
	/// </summary>
	[Fact]
	public void RemoveFileTranscriptSink_OnAKeyedBuilderWhileTheDirectoryIsSet_FailsThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(options =>
		{
			Domain(options);
			options.SessionLogDirectory = _temp.Path;
		}).UseSshLikeProtocol();
		_ = services.AddNetTiller(options =>
		{
			Domain(options);
			options.SessionLogDirectory = _temp.Path;
		}, LAB).UseSshLikeProtocol().ConfigureObservability(static observability => observability.RemoveFileTranscriptSink());
		ServiceProvider provider = Build(services);

		// Act
		NetTillerOptions defaults = OptionsOf(provider);
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => OptionsOf(provider, LAB));

		// Assert
		Assert.Equal(_temp.Path, defaults.SessionLogDirectory);
		Assert.Equal("[lab] " + REMOVED_TEXT, Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that a removal without a directory is fine, and that the client then keeps no transcript: nothing is written and no sink is given to the sessions.
	/// </summary>
	[Fact]
	public void RemoveFileTranscriptSink_WithoutADirectory_ValidatesAndKeepsNoTranscript()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol().ConfigureObservability(static observability => observability.RemoveFileTranscriptSink());
		ServiceProvider provider = Build(services);

		// Act
		NetTillerOptions options = OptionsOf(provider);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Assert
		Assert.Null(options.SessionLogDirectory);
		Assert.NotNull(client);
		Assert.Empty(Directory.GetFiles(_temp.Path));
	}

	/// <summary>
	/// Verifies that adding the sink back clears the problem: the options validate again and the sink is a member of the sinks of the client.
	/// </summary>
	[Fact]
	public void AddFileTranscriptSink_AfterARemovalWhileTheDirectoryIsSet_ValidatesAgain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(options =>
		{
			Domain(options);
			options.SessionLogDirectory = _temp.Path;
		}).UseSshLikeProtocol().ConfigureObservability(static observability => observability.RemoveFileTranscriptSink().AddFileTranscriptSink());
		ServiceProvider provider = Build(services);

		// Act
		NetTillerOptions options = OptionsOf(provider);

		// Assert
		Assert.Equal(_temp.Path, options.SessionLogDirectory);
		_ = provider.GetRequiredService<INetTillerClient>();
	}

	/// <summary>
	/// Verifies that the problem is decided when the options are validated, not when the verb is called: the same removal is fine for an options object that names no directory and fails for one that does, and the log
	/// holds no problem finding for it.
	/// </summary>
	[Fact]
	public void RemoveFileTranscriptSink_IsJudgedByTheOptionsAtValidationTime()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol().ConfigureObservability(static observability => observability.RemoveFileTranscriptSink());
		ServiceProvider provider = Build(services);
		FileTranscriptSinkValidator validator = Assert.Single(provider.GetServices<IValidateOptions<NetTillerOptions>>().OfType<FileTranscriptSinkValidator>());

		// Act
		ValidateOptionsResult without = validator.Validate(Options.DefaultName, new NetTillerOptions());
		ValidateOptionsResult with = validator.Validate(Options.DefaultName, new NetTillerOptions { SessionLogDirectory = _temp.Path });
		ValidateOptionsResult blank = validator.Validate(Options.DefaultName, new NetTillerOptions { SessionLogDirectory = "  " });
		ValidateOptionsResult unknown = validator.Validate("never-added", new NetTillerOptions { SessionLogDirectory = _temp.Path });

		// Assert
		Assert.True(without.Succeeded);
		Assert.True(with.Failed);
		Assert.True(blank.Succeeded);
		Assert.True(unknown.Succeeded);
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	#endregion

	#region RemoveDefaults

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> on the default builder removes the file transcript sink of the default domain and of no other, that it leaves the signature detector and the in-process lease, and that the
	/// <c>AddNetTiller</c> of a step layer that follows does not add the sink again.
	/// </summary>
	[Fact]
	public void RemoveDefaults_OnTheDefaultBuilder_RemovesTheFileSinkOfTheDefaultDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain, LAB).UseSshLikeProtocol();

		// Act
		_ = new NetTillerBuilder(services, null).RemoveDefaults();
		_ = services.AddNetTiller(Domain);
		ServiceProvider provider = Build(services);

		// Assert
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		Assert.False(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, null));
		Assert.True(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, LAB));
		Assert.Equal([Added(null), Added(LAB), Removed(null)], FileSinkRecords(catalog.History));
		_ = Assert.IsType<SignatureDeviceTypeDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
		_ = Assert.IsType<InProcessDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> on a keyed builder removes the sink of that domain, and that a directory in the options of that domain is then a problem of its validation.
	/// </summary>
	[Fact]
	public void RemoveDefaults_OnAKeyedBuilder_RemovesTheFileSinkOfThatDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		_ = services.AddNetTiller(options =>
		{
			Domain(options);
			options.SessionLogDirectory = _temp.Path;
		}, LAB).UseSshLikeProtocol().RemoveDefaults();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => OptionsOf(provider, LAB));

		// Assert
		Assert.True(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, null));
		Assert.False(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, FILE_SINK, LAB));
		Assert.Equal("[lab] " + REMOVED_TEXT, Assert.Single(failure.Failures));
	}

	#endregion
}
