// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the failure classifiers: the chain that asks them in registration order, the verbs that add, remove and reorder them, the table of the library as the fallback, and the consumers in the core (the audit trail and the sanitizer). The
/// connect retry of the resilience package reads the chain for the exceptions of a library under NetTiller, and its tests prove that.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FailureClassifierTests : IDisposable
{
	private static readonly FailureClassification _connectFailure = new(NetTillerFailureKind.ConnectFailed, IsRetriable: true, DeviceStateImpact.None);

	private readonly ManualTimeProvider _time = new();

	private readonly ScriptedDeviceFarm _farm;

	private readonly List<ServiceProvider> _providers = [];

	/// <summary>Initializes a new instance of the <see cref="FailureClassifierTests"/> class.</summary>
	public FailureClassifierTests()
	{
		_farm = new ScriptedDeviceFarm(_time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider;
	}

	private static List<Type> Order(IServiceProvider provider) => [.. provider.GetServices<IFailureClassifier>().Select(static classifier => classifier.GetType())];

	private static List<FeatureFinding> FindingsOf(ServiceProvider provider) => [.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == FeatureSeams.FAILURE_CLASSIFIER)];

	#region The chain

	/// <summary>
	/// Verifies that the first classifier that knows the exception decides, and that the order is the order of the chain.
	/// </summary>
	[Fact]
	public void Classify_WithTwoClassifiersThatKnowTheException_TheFirstDecides()
	{
		// Arrange
		FailureClassifierChain chain = new([new FixedClassifier(_connectFailure), new FixedClassifier(new FailureClassification(NetTillerFailureKind.ReadFailed, IsRetriable: false, DeviceStateImpact.Changed))]);

		// Act
		FailureClassification? classification = chain.Classify(new VendorException());

		// Assert
		Assert.Equal(_connectFailure, classification);
	}

	/// <summary>
	/// Verifies that a classifier that does not know the exception leaves it to the next one.
	/// </summary>
	[Fact]
	public void Classify_WhenAClassifierDefers_AsksTheNextOne()
	{
		// Arrange
		FailureClassifierChain chain = new([new FixedClassifier(null), new FixedClassifier(_connectFailure)]);

		// Act
		FailureClassification? classification = chain.Classify(new VendorException());

		// Assert
		Assert.Equal(_connectFailure, classification);
	}

	/// <summary>
	/// Verifies that a classifier that throws leaves the exception to the next one: a failure is being reported while the chain runs, and a classifier must not replace it.
	/// </summary>
	[Fact]
	public void Classify_WhenAClassifierThrows_AsksTheNextOne()
	{
		// Arrange
		FailureClassifierChain chain = new([new ThrowingClassifier(), new FixedClassifier(_connectFailure)]);

		// Act
		FailureClassification? classification = chain.Classify(new VendorException());

		// Assert
		Assert.Equal(_connectFailure, classification);
	}

	/// <summary>
	/// Verifies that an exception that no classifier knows is not classified by the chain, and that an empty chain classifies nothing.
	/// </summary>
	[Fact]
	public void Classify_WhenNoClassifierKnowsTheException_ReturnsNull()
	{
		// Arrange
		FailureClassifierChain chain = new([new FixedClassifier(null)]);
		FailureClassifierChain empty = new([]);

		// Act
		FailureClassification? unknown = chain.Classify(new VendorException());
		FailureClassification? nothing = empty.Classify(new VendorException());

		// Assert
		Assert.Null(unknown);
		Assert.Null(nothing);
	}

	/// <summary>
	/// Verifies that the chain never classifies an exception of NetTiller: a classifier that claims everything does not change the kind of any exception of the library, which classifies itself from the table, and no
	/// classifier is even asked.
	/// </summary>
	[Fact]
	public void Classify_OfAnExceptionOfNetTiller_AsksNoClassifierAndLeavesTheTableInForce()
	{
		// Arrange
		FixedClassifier claimsEverything = new(new FailureClassification(NetTillerFailureKind.ReadFailed, IsRetriable: false, DeviceStateImpact.Changed));
		FailureClassifierChain chain = new([claimsEverything]);
		DeviceAuthenticationException own = new("denied");

		// Act
		FailureClassification? classification = chain.Classify(own);

		// Assert
		Assert.Null(classification);
		Assert.Equal(0, claimsEverything.Calls);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, own.FailureKind);
		Assert.False(own.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, own.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that the chain refuses a missing argument.
	/// </summary>
	[Fact]
	public void Chain_WithMissingArguments_Throws()
	{
		// Arrange
		FailureClassifierChain chain = new([]);

		// Act
		ArgumentNullException classifiers = Assert.Throws<ArgumentNullException>(() => new FailureClassifierChain(null!));
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => chain.Classify(null!));

		// Assert
		Assert.Equal("classifiers", classifiers.ParamName);
		Assert.Equal("exception", exception.ParamName);
	}

	/// <summary>
	/// Verifies that the tree of a failure is classified by the first exception of NetTiller in it, whatever the classifiers say about the foreign exception around it, and that no classifier is asked: the exception of the library
	/// classifies itself from its failure data.
	/// </summary>
	[Fact]
	public void ClassifyTree_WithAnExceptionOfNetTillerInsideAForeignWrapper_ClassifiesItAsThatException()
	{
		// Arrange
		FixedClassifier claimsEverything = new(new FailureClassification(NetTillerFailureKind.ReadFailed, IsRetriable: false, DeviceStateImpact.Changed));
		FailureClassifierChain chain = new([claimsEverything]);
		VendorException wrapper = new("wrapper", new DeviceConnectionException("down"));

		// Act
		FailureClassification? classification = chain.ClassifyTree(wrapper);

		// Assert
		Assert.Equal(new FailureClassification(NetTillerFailureKind.ConnectFailed, IsRetriable: true, DeviceStateImpact.Unknown), classification);
		Assert.Equal(0, claimsEverything.Calls);
	}

	/// <summary>
	/// Verifies that when the tree holds no exception of NetTiller, the first exception of it that a classifier knows decides, outermost first: the foreign wrapper that no classifier knows is passed over.
	/// </summary>
	[Fact]
	public void ClassifyTree_WithAForeignExceptionInsideAnotherForeignOne_UsesTheFirstThatAClassifierKnows()
	{
		// Arrange
		FailureClassifierChain chain = new([new DecidesConnectFailure()]);
		InvalidOperationException wrapper = new("wrapper", new VendorException());

		// Act
		FailureClassification? classification = chain.ClassifyTree(wrapper);

		// Assert
		Assert.Equal(_connectFailure, classification);
	}

	/// <summary>
	/// Verifies that a tree that no classifier knows and that holds no exception of NetTiller is not classified.
	/// </summary>
	[Fact]
	public void ClassifyTree_WhenNothingInTheTreeIsKnown_ReturnsNull()
	{
		// Arrange
		FailureClassifierChain chain = new([new DecidesConnectFailure()]);

		// Act
		FailureClassification? classification = chain.ClassifyTree(new InvalidOperationException("wrapper", new IOException("reset")));
		FailureClassification? withoutClassifiers = new FailureClassifierChain([]).ClassifyTree(new VendorException());

		// Assert
		Assert.Null(classification);
		Assert.Null(withoutClassifiers);
	}

	/// <summary>
	/// Verifies that the members of an aggregate are looked at in order, the first exception of NetTiller among them deciding.
	/// </summary>
	[Fact]
	public void ClassifyTree_WithAnAggregate_LooksAtItsMembersInOrder()
	{
		// Arrange
		FailureClassifierChain chain = new([]);
		AggregateException aggregate = new(new InvalidOperationException("first"), new DeviceAuthenticationException("denied"), new DeviceConnectionException("down"));

		// Act
		FailureClassification? classification = chain.ClassifyTree(aggregate);

		// Assert
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, classification?.Kind);
		Assert.False(classification?.IsRetriable);
	}

	/// <summary>
	/// Verifies that the descent into a deep or cyclic chain stops after 64 exceptions, so a hostile chain cannot hang the caller: an exception that a classifier knows at the 64th place is found, and one at the 65th is not.
	/// </summary>
	[Fact]
	public void ClassifyTree_WithADeepChain_StopsAfterSixtyFourExceptions()
	{
		// Arrange
		FailureClassifierChain chain = new([new DecidesConnectFailure()]);

		// Act
		FailureClassification? last = chain.ClassifyTree(Chain(depth: 64));
		FailureClassification? beyond = chain.ClassifyTree(Chain(depth: 65));

		// Assert
		Assert.Equal(_connectFailure, last);
		Assert.Null(beyond);
	}

	/// <summary>
	/// Verifies that classifying the tree of a missing failure is refused.
	/// </summary>
	[Fact]
	public void ClassifyTree_WithAMissingException_Throws()
	{
		// Arrange
		FailureClassifierChain chain = new([]);

		// Act
		ArgumentNullException error = Assert.Throws<ArgumentNullException>(() => chain.ClassifyTree(null!));

		// Assert
		Assert.Equal("exception", error.ParamName);
	}

	// A chain of wrappers: the exception that a classifier knows (a VendorException) lies below the given number of foreign exceptions.
	private static Exception Chain(int depth)
	{
		Exception current = new VendorException();
		for (int level = 1; level < depth; level++)
		{
			current = new InvalidOperationException("level " + level, current);
		}

		return current;
	}

	#endregion

	#region The verbs

	/// <summary>
	/// Verifies that the classifiers are registered in call order, that the container resolves one chain over them, and that the chain asks them in that order.
	/// </summary>
	[Fact]
	public void AddFailureClassifier_RegistersTheClassifiersInCallOrder()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol().AddFailureClassifier<DecidesConnectFailure>().AddFailureClassifier<DecidesReadFailure>();
		ServiceProvider provider = Build(services);

		// Act
		FailureClassifierChain chain = provider.GetRequiredService<FailureClassifierChain>();
		FailureClassification? classification = chain.Classify(new VendorException());

		// Assert
		Assert.Equal([typeof(DecidesConnectFailure), typeof(DecidesReadFailure)], Order(provider));
		Assert.Same(chain, provider.GetRequiredService<FailureClassifierChain>());
		Assert.Equal(NetTillerFailureKind.ConnectFailed, classification?.Kind);
	}

	/// <summary>
	/// Verifies that the chain follows the other order when the classifiers are added in the other order.
	/// </summary>
	[Fact]
	public void AddFailureClassifier_InTheOtherOrder_TheOtherClassifierDecides()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol().AddFailureClassifier<DecidesReadFailure>().AddFailureClassifier<DecidesConnectFailure>();
		ServiceProvider provider = Build(services);

		// Act
		FailureClassification? classification = provider.GetRequiredService<FailureClassifierChain>().Classify(new VendorException());

		// Assert
		Assert.Equal(NetTillerFailureKind.ReadFailed, classification?.Kind);
	}

	/// <summary>
	/// Verifies that adding a classifier twice registers it once and records it once, in the scope of the whole container, under the owner of the core.
	/// </summary>
	[Fact]
	public void AddFailureClassifier_Twice_RegistersAndRecordsOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol().AddFailureClassifier<DecidesConnectFailure>().AddFailureClassifier<DecidesConnectFailure>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal([typeof(DecidesConnectFailure)], Order(provider));
		Assert.Equal(
			[new FeatureRecord(FeatureSeams.FAILURE_CLASSIFIER, "DecidesConnectFailure", FeatureAction.Added, FeatureScope.Container, null, FeatureOwners.CORE)],
			catalog.History);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that a classifier added from the builder of a credential domain applies to every domain and is information, not a problem.
	/// </summary>
	[Fact]
	public void AddFailureClassifier_FromAKeyedBuilder_IsInformationThatItAppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").UseSshLikeProtocol().AddFailureClassifier<DecidesConnectFailure>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureFinding finding = Assert.Single(FindingsOf(provider));

		// Assert
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal("lab", finding.Domain);
		Assert.Equal("DecidesConnectFailure", finding.Key);
		Assert.Equal([typeof(DecidesConnectFailure)], Order(provider));
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that removing a classifier takes it out of the chain and leaves the order of the others.
	/// </summary>
	[Fact]
	public void RemoveFailureClassifier_TakesTheClassifierOutAndKeepsTheOrderOfTheOthers()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol().AddFailureClassifier<DecidesConnectFailure>().AddFailureClassifier<DecidesReadFailure>().AddFailureClassifier<DecidesNothing>().RemoveFailureClassifier<DecidesReadFailure>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal([typeof(DecidesConnectFailure), typeof(DecidesNothing)], Order(provider));
		Assert.False(catalog.Has(FeatureSeams.FAILURE_CLASSIFIER, "DecidesReadFailure", null));
		Assert.True(catalog.Has(FeatureSeams.FAILURE_CLASSIFIER, "DecidesConnectFailure", null));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that removing a classifier that was never added is information, not a problem.
	/// </summary>
	[Fact]
	public void RemoveFailureClassifier_OfAClassifierThatIsNotThere_IsInformation()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol().RemoveFailureClassifier<DecidesReadFailure>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureFinding finding = Assert.Single(FindingsOf(provider));

		// Assert
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Empty(Order(provider));
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that the order verb puts the listed classifiers first, in the order listed, and leaves the others in their order.
	/// </summary>
	[Fact]
	public void UpdateFailureClassifierOrder_MovesTheListedClassifiersToTheFront()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol()
			.AddFailureClassifier<DecidesConnectFailure>()
			.AddFailureClassifier<DecidesReadFailure>()
			.AddFailureClassifier<DecidesNothing>()
			.UpdateFailureClassifierOrder(typeof(DecidesNothing), typeof(DecidesReadFailure));
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FailureClassification? classification = provider.GetRequiredService<FailureClassifierChain>().Classify(new VendorException());

		// Assert
		Assert.Equal([typeof(DecidesNothing), typeof(DecidesReadFailure), typeof(DecidesConnectFailure)], Order(provider));
		Assert.Equal(NetTillerFailureKind.ReadFailed, classification?.Kind);
		Assert.Equal(2, catalog.History.Count(static record => record.Action == FeatureAction.Updated));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that an order that lists a classifier that was never added is a problem with fixed text, while the classifiers that are there are still moved.
	/// </summary>
	[Fact]
	public void UpdateFailureClassifierOrder_WithAClassifierThatIsNotThere_IsAProblemAndMovesTheOthers()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol()
			.AddFailureClassifier<DecidesConnectFailure>()
			.AddFailureClassifier<DecidesReadFailure>()
			.UpdateFailureClassifierOrder(typeof(DecidesNothing), typeof(DecidesReadFailure));
		ServiceProvider provider = Build(services);

		// Act
		FeatureFinding problem = Assert.Single(FindingsOf(provider));
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal("DecidesNothing", problem.Key);
		Assert.Equal("There was nothing to update, so this call changed nothing.", problem.Text);
		Assert.Equal([typeof(DecidesReadFailure), typeof(DecidesConnectFailure)], Order(provider));
		Assert.Single(failure.Failures);
	}

	/// <summary>
	/// Verifies that the verbs refuse missing arguments.
	/// </summary>
	[Fact]
	public void Verbs_WithMissingArguments_Throw()
	{
		// Arrange
		INetTillerBuilder missing = null!;
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol();

		// Act
		ArgumentNullException add = Assert.Throws<ArgumentNullException>(() => missing.AddFailureClassifier<DecidesNothing>());
		ArgumentNullException remove = Assert.Throws<ArgumentNullException>(() => missing.RemoveFailureClassifier<DecidesNothing>());
		ArgumentNullException order = Assert.Throws<ArgumentNullException>(() => missing.UpdateFailureClassifierOrder(typeof(DecidesNothing)));
		ArgumentNullException types = Assert.Throws<ArgumentNullException>(() => builder.UpdateFailureClassifierOrder(null!));
		ArgumentNullException nothing = Assert.Throws<ArgumentNullException>(() => builder.UpdateFailureClassifierOrder(typeof(DecidesNothing), null!));

		// Assert
		Assert.Equal("builder", add.ParamName);
		Assert.Equal("builder", remove.ParamName);
		Assert.Equal("builder", order.ParamName);
		Assert.Equal("order", types.ParamName);
		Assert.Equal("order", nothing.ParamName);
	}

	#endregion

	#region The consumers in the core

	/// <summary>
	/// Verifies that the audit event of an operation that failed with a foreign exception carries the category that the classifiers of the container give it, which it does not carry without a classifier.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddFailureClassifier_ForAForeignFailure_GivesTheAuditEventItsFailureKind()
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingAuditSink control = new();
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceSessionFactory>(new FlakyFactory(_farm.Factory, failures: 1));
		_ = services.AddNetTillerWithoutDefaultRecords(static o => Domain(o)).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddLinuxDriver()).ConfigureGovernance(governance => governance.AddAuditSink(sink)).AddFailureClassifier<DecidesReadFailure>();
		ServiceCollection withoutClassifier = new();
		withoutClassifier.AddSingleton<TimeProvider>(_time);
		withoutClassifier.AddSingleton<IDeviceSessionFactory>(new FlakyFactory(_farm.Factory, failures: 1));
		_ = withoutClassifier.AddNetTillerWithoutDefaultRecords(static o => Domain(o)).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddLinuxDriver()).ConfigureGovernance(governance => governance.AddAuditSink(control));

		// Act
		_ = await Assert.ThrowsAsync<VendorException>(() => Build(services).GetRequiredService<INetTillerClient>().SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<VendorException>(() => Build(withoutClassifier).GetRequiredService<INetTillerClient>().SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ReadFailed, Assert.Single(sink.Events).FailureKind);
		Assert.Null(Assert.Single(control.Events).FailureKind);
	}

	/// <summary>
	/// Verifies that the diagnostic of a failure carries the classification that the classifiers give a foreign exception inside a wrapper, and that a classifier is not asked about a cancellation, which stays
	/// unclassified whatever the classifiers claim, as the failure mappers of the steps and of the activities treat it.
	/// </summary>
	[Fact]
	public void Describe_WithAClassifierThatClaimsEverything_ClassifiesAForeignFailureButNotACancellation()
	{
		// Arrange
		FixedClassifier claimsEverything = new(_connectFailure);

		// Act
		DeviceFailureDiagnostic foreign = DeviceExceptionSanitizer.Describe(new InvalidOperationException("wrapper", new VendorException("secret device text")), claimsEverything);
		DeviceFailureDiagnostic canceled = DeviceExceptionSanitizer.Describe(new OperationCanceledException(), claimsEverything);
		DeviceFailureDiagnostic own = DeviceExceptionSanitizer.Describe(new InvalidOperationException("wrapper", new DeviceAuthenticationException("denied")), claimsEverything);

		// Assert
		Assert.True(foreign.IsClassified);
		Assert.Equal(NetTillerFailureKind.ConnectFailed, foreign.FailureKind);
		Assert.True(foreign.IsRetriable);
		Assert.Null(foreign.Message);
		Assert.False(canceled.IsClassified);
		Assert.True(canceled.IsCanceled);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, own.FailureKind);
		Assert.False(own.IsRetriable);
	}

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = TestSessions.PASSWORD;
		options.Port = 22;
	}

	#endregion

	private sealed class VendorException : Exception
	{
		public VendorException()
		{
		}

		public VendorException(string message)
			: base(message)
		{
		}

		public VendorException(string message, Exception innerException)
			: base(message, innerException)
		{
		}
	}

	private sealed class FixedClassifier(FailureClassification? answer) : IFailureClassifier
	{
		public int Calls { get; private set; }

		public FailureClassification? Classify(Exception exception)
		{
			Calls++;
			return answer;
		}
	}

	private sealed class ThrowingClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => throw new InvalidOperationException("broken classifier");
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class DecidesConnectFailure : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => exception is VendorException ? new FailureClassification(NetTillerFailureKind.ConnectFailed, IsRetriable: true, DeviceStateImpact.None) : null;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class DecidesReadFailure : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => exception is VendorException ? new FailureClassification(NetTillerFailureKind.ReadFailed, IsRetriable: true, DeviceStateImpact.Unknown) : null;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class DecidesNothing : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => null;
	}

	private sealed class FlakyFactory(IDeviceSessionFactory inner, int failures, Exception? failure = null) : IDeviceSessionFactory
	{
		private int _remaining = failures;

		public int Attempts { get; private set; }

		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			Attempts++;
			if (_remaining > 0)
			{
				_remaining--;
				throw failure ?? new VendorException();
			}

			return inner.ConnectAsync(options, cancellationToken);
		}
	}
}
