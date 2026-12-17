// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.TestKit.Fixtures.ProtocolRegistrations;

namespace GoldBull.NetTiller.Core.Transport;

public sealed partial class UseCustomProtocolTests
{
	#region Exclusive per credential domain

	/// <summary>
	/// Verifies that repeating the same selection leaves one factory registration and the protocol in force once, and records the repeat as a replacement that is information.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseCustomProtocol_Twice_LeavesOneFactoryRegistration_AndRecordsReplacedAsInformation(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords(serviceKey: domain);
		StubFactory second = new(LINK);

		// Act
		_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK)).UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), second);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([LINK], FactoryNames(provider, domain));
		Assert.Same(second, keyed ? provider.GetRequiredKeyedService<IDeviceTransportFactory>(LAB) : Assert.Single(provider.GetServices<IDeviceTransportFactory>()));
		Assert.Equal([Record(LINK, FeatureAction.Replaced, OWNER, domain)], CatalogOf(provider).Effective);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER, domain), Record(LINK, FeatureAction.Replaced, OWNER, domain)], CatalogOf(provider).History);
		FeatureFinding finding = Assert.Single(ProtocolFindings(provider));
		Assert.Equal(new FeatureFinding(FeatureSeams.SESSION_PROTOCOL, LINK, domain, FeatureSeverity.Information, FeatureOperations.SELECTION_REPLACED, OWNER), finding);
	}

	/// <summary>
	/// Verifies that selecting another protocol replaces the first one: only the second factory is registered and in force, the history keeps both selections, and the replacement is information, with the wording that
	/// names another package when another package made the first selection.
	/// </summary>
	/// <param name="sameOwner">Whether both selections come from one owner.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void UseCustomProtocol_WithAnotherName_ReplacesTheFirstProtocol_AsInformation(bool sameOwner)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		string secondOwner = sameOwner ? OWNER : OTHER_OWNER;

		// Act
		_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK)).UseCustomProtocol(secondOwner, TransportDescriptor.ForCustom(OTHER_LINK), new StubFactory(OTHER_LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([OTHER_LINK], FactoryNames(provider, null));
		Assert.Equal([Record(OTHER_LINK, FeatureAction.Replaced, secondOwner)], CatalogOf(provider).Effective);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER), Record(OTHER_LINK, FeatureAction.Replaced, secondOwner)], CatalogOf(provider).History);
		FeatureFinding finding = Assert.Single(ProtocolFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(sameOwner ? FeatureOperations.SELECTION_REPLACED : FeatureOperations.SELECTION_REPLACED_OF_ANOTHER_OWNER, finding.Text);
		Assert.Equal(secondOwner, finding.Owner);
	}

	/// <summary>
	/// Verifies that a selection removes a factory the host registered in the service collection for the domain, because the domain has one session protocol.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseCustomProtocol_RemovesAFactoryThatWasRegisteredDirectlyForTheDomain(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();
		if (keyed)
		{
			_ = services.AddKeyedSingleton<IDeviceTransportFactory>(LAB, new StubFactory("direct"));
		}
		else
		{
			_ = services.AddSingleton<IDeviceTransportFactory>(new StubFactory("direct"));
		}

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: domain).UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([LINK], FactoryNames(provider, domain));
	}

	/// <summary>
	/// Verifies that the credential domains select independently: a selection in one domain neither removes the factory nor changes the protocol in force of another, and each domain keeps its own history.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_InTwoDomains_LeavesTheSelectionOfEachDomainAlone()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: LAB).UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(OTHER_LINK), new StubFactory(OTHER_LINK));

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: LAB).UseCustomProtocol(OTHER_OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([LINK], FactoryNames(provider, null));
		Assert.Equal([LINK], FactoryNames(provider, LAB));
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER), Record(LINK, FeatureAction.Replaced, OTHER_OWNER, LAB)], CatalogOf(provider).Effective);
		Assert.Equal(FeatureSeverity.Information, Assert.Single(ProtocolFindings(provider)).Severity);
	}

	/// <summary>
	/// Verifies that a selection reports no problem however it is repeated or replaced inside one builder, so the host starts.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_RepeatedAndReplacedInOneBuilder_NeverMakesTheOptionsFail()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = builder
			.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK))
			.UseCustomProtocol(OTHER_OWNER, TransportDescriptor.ForCustom(OTHER_LINK), new StubFactory(OTHER_LINK))
			.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		Assert.NotNull(options);
		Assert.DoesNotContain(ProtocolFindings(provider), static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Equal([LINK], FactoryNames(provider, null));
	}

	#endregion
}
