// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.TestKit.Fixtures.ProtocolRegistrations;

namespace GoldBull.NetTiller.Core.Transport;

public sealed partial class UseCustomProtocolTests
{
	#region Updating the selected protocol

	/// <summary>
	/// Verifies that an update of the protocol in force runs the change once, is recorded as updated, keeps the record that put the protocol in force, and reports nothing.
	/// </summary>
	[Fact]
	public void UpdateCustomProtocol_WhenTheProtocolIsSelected_RunsTheChange_AndRecordsUpdated()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		int changes = 0;

		// Act
		INetTillerBuilder returned = builder.UpdateCustomProtocol(OTHER_OWNER, LINK, () => changes++);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal(1, changes);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER)], CatalogOf(provider).Effective);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER), Record(LINK, FeatureAction.Updated, OTHER_OWNER)], CatalogOf(provider).History);
		Assert.Empty(ProtocolFindings(provider));
	}

	/// <summary>
	/// Verifies that an update of a protocol that is not in force is a problem with fixed text, records no update, and does not run the change, whether nothing was selected or another protocol was.
	/// </summary>
	/// <param name="anotherSelected">Whether another protocol is selected in the domain.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UpdateCustomProtocol_WhenTheProtocolIsAbsent_RecordsAProblem_AndDoesNotRunTheChange(bool anotherSelected)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		if (anotherSelected)
		{
			_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(OTHER_LINK), new StubFactory(OTHER_LINK));
		}

		int changes = 0;

		// Act
		_ = builder.UpdateCustomProtocol(OWNER, LINK, () => changes++);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(0, changes);
		FeatureFinding problem = Assert.Single(ProtocolFindings(provider));
		Assert.Equal(new FeatureFinding(FeatureSeams.SESSION_PROTOCOL, LINK, null, FeatureSeverity.Problem, FeatureOperations.NOTHING_TO_UPDATE, OWNER), problem);
		Assert.DoesNotContain(CatalogOf(provider).History, static record => record.Action == FeatureAction.Updated);
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.Single(failure.Failures);
	}

	/// <summary>
	/// Verifies that an update after the protocol was replaced by another one is a problem as well, because the update would change what is no longer in force.
	/// </summary>
	[Fact]
	public void UpdateCustomProtocol_AfterTheProtocolWasReplaced_RecordsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords()
			.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK))
			.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(OTHER_LINK), new StubFactory(OTHER_LINK));

		// Act
		_ = builder.UpdateCustomProtocol(OWNER, LINK, static () => throw new InvalidOperationException("must not run"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Contains(ProtocolFindings(provider), static finding => finding.Severity == FeatureSeverity.Problem && finding.Text == FeatureOperations.NOTHING_TO_UPDATE);
	}

	/// <summary>
	/// Verifies that the name of an update is judged with the grammar of the name of a protocol, not the wider one of the feature log: a name that no protocol can have is refused with text that does not repeat it, and nothing is recorded.
	/// </summary>
	/// <param name="name">A name that is valid for the feature log and cannot be the name of a protocol.</param>
	[Theory]
	[InlineData("Acme.Link")]
	[InlineData("acme_link")]
	[InlineData("1acme")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
	public void UpdateCustomProtocol_WithANameNoProtocolCanHave_Throws_AndRecordsNothing(string name)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		int changes = 0;

		// Act
		ArgumentException failure = Assert.ThrowsAny<ArgumentException>(() => builder.UpdateCustomProtocol(OWNER, name, () => changes++));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(0, changes);
		Assert.DoesNotContain(name, failure.Message, StringComparison.Ordinal);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER)], CatalogOf(provider).History);
	}

	/// <summary>
	/// Verifies that the name of an update is compared with the name of the protocol in force without regard to case, as the documentation says.
	/// </summary>
	[Fact]
	public void UpdateCustomProtocol_WithTheNameInAnotherCase_UpdatesTheProtocolInForce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		int changes = 0;

		// Act
		_ = builder.UpdateCustomProtocol(OTHER_OWNER, LINK.ToUpperInvariant(), () => changes++);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(1, changes);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER), Record(LINK, FeatureAction.Updated, OTHER_OWNER)], CatalogOf(provider).History);
	}

	#endregion
}
