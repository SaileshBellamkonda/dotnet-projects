// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of what the feature log does with the transport names that the verbs of packages claim: two owners that add one name in one credential domain are a reported problem, whereas the same owner again, one
/// owner in several domains, a takeover by the host with <c>UseCustomProtocol</c> and a factory that nobody recorded are not.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TransportConflictTests
{
	private const string FIRST = "Acme.First";

	private const string SECOND = "Acme.Second";

	private const string THIRD = "Acme.Third";

	private const string HOST = "Acme.Host";

	private const string LINK = "acme-link";

	// The fixed text of the problem, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	private static string ProblemMessage(string transport) => $"NetTiller feature problem on the seam 'session-protocol' (key '{transport}'): {ADDED_TEXT}";

	private static FeatureCatalog CatalogOf(ServiceProvider provider) => provider.GetRequiredService<FeatureCatalog>();

	private static List<FeatureFinding> TransportFindings(ServiceProvider provider) => [.. CatalogOf(provider).Findings.Where(static finding => finding.Seam == FeatureSeams.SESSION_PROTOCOL)];

	// A verb of a package that supplies transports and adds them one by one: it registers the factory for the credential domain of the builder, as UseCustomProtocol does, and adds the name to the feature log under the owner of the package.
	private static INetTillerBuilder AddLink(INetTillerBuilder builder, string owner, string name, IDeviceTransportFactory? factory = null)
	{
		IDeviceTransportFactory registered = factory ?? new PackageFactory(name);
		if (builder.Name is null)
		{
			builder.Services.AddSingleton(registered);
		}
		else
		{
			builder.Services.AddKeyedSingleton(builder.Name, registered);
		}

		_ = FeatureOperations.Add(builder, owner, FeatureSeams.SESSION_PROTOCOL, name, FeatureScope.Domain);
		return builder;
	}

	#region The problem: two owners on one name

	/// <summary>
	/// Verifies that two owners that add one transport name in one credential domain are a problem with fixed text, and that the finding names the transport and the owner that came second.
	/// </summary>
	[Fact]
	public void AddTransport_ByTwoOwnersOnOneName_ReportsAProblemWithFixedText()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = AddLink(AddLink(builder, FIRST, LINK), SECOND, LINK);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding problem = Assert.Single(TransportFindings(provider));
		Assert.Equal(new FeatureFinding(FeatureSeams.SESSION_PROTOCOL, LINK, null, FeatureSeverity.Problem, ADDED_TEXT, SECOND), problem);
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.Equal(
			"NetTiller feature problem on the seam 'session-protocol' (key 'acme-link'): The item was added before by another package, so this call changed nothing. Add it from one package only.",
			Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that the message names only remedies that clear the problem: the name is claimed by the verbs of two packages, so a host's <c>UseCustomProtocol</c> is not offered as a way out.
	/// </summary>
	[Fact]
	public void AddTransport_ByTwoOwnersOnOneName_MessageDoesNotOfferUseCustomProtocolAsARemedy()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = AddLink(AddLink(services.AddNetTillerWithoutDefaultRecords(), FIRST, LINK), SECOND, LINK);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding problem = Assert.Single(TransportFindings(provider));
		Assert.DoesNotContain("UseCustomProtocol", problem.Text, StringComparison.Ordinal);
		Assert.Contains("Add it from one package only", problem.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies what the message says: a host that selects its own factory with <c>UseCustomProtocol</c> for the name, before or after the two owners, does not clear the conflict between them, and the options fail with the one
	/// message either way.
	/// </summary>
	/// <param name="hostFirst">Whether the host selects its factory before the owners add the name.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseCustomProtocol_ByTheHostForTwoConflictingOwners_DoesNotClearTheProblem(bool hostFirst)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		PackageFactory host = new(LINK);

		// Act
		if (hostFirst)
		{
			_ = builder.UseCustomProtocol(HOST, TransportDescriptor.ForCustom(LINK), host);
		}

		_ = AddLink(AddLink(builder, FIRST, LINK), SECOND, LINK);
		if (!hostFirst)
		{
			_ = builder.UseCustomProtocol(HOST, TransportDescriptor.ForCustom(LINK), host);
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.Equal([ProblemMessage(LINK)], failure.Failures);
	}

	/// <summary>
	/// Verifies that the conflict is reported and not enforced: both verbs register their factory, and the first use of the client fails with an <see cref="OptionsValidationException"/> that carries the fixed text.
	/// </summary>
	[Fact]
	public void AddTransport_ByTwoOwnersOnOneName_RegistersBoth_AndFailsTheFirstUseOfTheClient()
	{
		// Arrange
		ServiceCollection services = new();
		PackageFactory first = new(LINK);
		PackageFactory second = new(LINK);
		_ = AddLink(AddLink(services.AddNetTillerWithoutDefaultRecords(), FIRST, LINK, first), SECOND, LINK, second);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<INetTillerClient>());

		// Assert
		Assert.Equal([first, second], provider.GetServices<IDeviceTransportFactory>());
		Assert.Contains(ProblemMessage(LINK), failure.Failures);
	}

	/// <summary>
	/// Verifies that a transport name belongs to a credential domain: two owners that add one name in two different domains are not a problem, and every domain has the name in force.
	/// </summary>
	[Fact]
	public void AddTransport_ByTwoOwnersInTwoDomains_IsNotAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = AddLink(services.AddNetTillerWithoutDefaultRecords(), FIRST, LINK);
		_ = AddLink(services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab"), SECOND, LINK);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = CatalogOf(provider);

		// Assert
		Assert.Empty(TransportFindings(provider));
		Assert.True(catalog.Has(FeatureSeams.SESSION_PROTOCOL, LINK));
		Assert.True(catalog.Has(FeatureSeams.SESSION_PROTOCOL, LINK, "lab"));
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		_ = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab");
	}

	/// <summary>
	/// Verifies that transport names are compared ignoring case, as the transport factories are, and that the finding carries the spelling of the owner that came second.
	/// </summary>
	[Fact]
	public void AddTransport_ByTwoOwnersOnOneNameInTwoSpellings_ReportsAProblem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = AddLink(AddLink(services.AddNetTillerWithoutDefaultRecords(), FIRST, LINK), SECOND, "ACME-Link");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding problem = Assert.Single(TransportFindings(provider));
		Assert.Equal("ACME-Link", problem.Key);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
	}

	/// <summary>
	/// Verifies that each shared name is a problem of its own, in the order the later owner adds them, so that a host sees every one in a single message.
	/// </summary>
	[Fact]
	public void AddTransport_ByTwoOwnersSharingSeveralNames_ReportsEachOne()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		foreach (string name in (string[])["a-link", "b-link", "c-link"])
		{
			_ = AddLink(builder, FIRST, name);
		}

		foreach (string name in (string[])["b-link", "d-link", "a-link"])
		{
			_ = AddLink(builder, SECOND, name);
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["b-link", "a-link"], TransportFindings(provider).Select(static finding => finding.Key));
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.Equal([ProblemMessage("b-link"), ProblemMessage("a-link")], failure.Failures);
	}

	/// <summary>
	/// Verifies that an owner is compared with every owner before it: a third owner that shares one name with each of the other two is a problem with each of them.
	/// </summary>
	[Fact]
	public void AddTransport_ByAThirdOwnerSharingWithTheOtherTwo_NamesEachOfThem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = AddLink(builder, FIRST, "x-link");
		_ = AddLink(builder, SECOND, "y-link");

		// Act
		_ = AddLink(AddLink(builder, THIRD, "x-link"), THIRD, "y-link");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		List<FeatureFinding> problems = TransportFindings(provider);
		Assert.Equal(["x-link", "y-link"], problems.Select(static finding => finding.Key));
		Assert.All(problems, static finding => Assert.Equal(THIRD, finding.Owner));
	}

	/// <summary>
	/// Verifies that the same conflict, made again, is listed for each call but reported once by the validation, because the messages are fixed text.
	/// </summary>
	[Fact]
	public void AddTransport_ConflictRepeated_IsListedEachTimeAndReportedOnceByTheValidation()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = AddLink(AddLink(services.AddNetTillerWithoutDefaultRecords(), FIRST, LINK), SECOND, LINK);

		// Act
		_ = AddLink(builder, SECOND, LINK);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(2, TransportFindings(provider).Count);
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.Equal([ProblemMessage(LINK)], failure.Failures);
	}

	#endregion

	#region A name that a verb selected

	/// <summary>
	/// Verifies that the check reads the log only: two owners that select one transport with <c>UseCustomProtocol</c> are not a problem; the second selection replaces the first, which is information.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_ByTwoOwnersOnOneName_IsInformationOnly()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords()
			.UseCustomProtocol(FIRST, TransportDescriptor.ForCustom(LINK), new PackageFactory(LINK))
			.UseCustomProtocol(SECOND, TransportDescriptor.ForCustom(LINK), new PackageFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding finding = Assert.Single(TransportFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureOperations.SELECTION_REPLACED_OF_ANOTHER_OWNER, finding.Text);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	#endregion

	#region Names that are not valid

	/// <summary>
	/// Verifies that a name outside the grammar never reaches a finding or a message: both owners are refused with a message that does not quote it, and nothing is written.
	/// </summary>
	/// <param name="transport">A transport name that is not valid.</param>
	[Theory]
	[InlineData("secret value")]
	[InlineData("secret\nvalue")]
	[InlineData("secret'value")]
	public void AddTransport_ByTwoOwnersOnANameThatIsNotValid_ThrowsAndNeverQuotesIt(string transport)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		ArgumentException first = Assert.Throws<ArgumentException>(() => AddLink(builder, FIRST, transport));
		ArgumentException second = Assert.Throws<ArgumentException>(() => AddLink(builder, SECOND, transport));

		// Assert
		Assert.DoesNotContain("secret", first.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("secret", second.Message, StringComparison.Ordinal);
		FeatureLog log = FeatureLog.For(services);
		Assert.Empty(log.History);
		Assert.Empty(log.Findings);
	}

	#endregion

	private static bool TryReadOptions(ServiceProvider provider)
	{
		try
		{
			_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
			return true;
		}
		catch (OptionsValidationException)
		{
			return false;
		}
	}

	/// <summary>A transport factory that a package or the host registers; it opens nothing.</summary>
	private sealed class PackageFactory(string name) : IDeviceTransportFactory
	{
		public string Name => name;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
