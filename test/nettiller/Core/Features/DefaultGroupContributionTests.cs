// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the contribution of a default group by a package: the call <see cref="DefaultGroups.Contribute"/> before and after the first <c>AddNetTiller</c>, the order after the groups of NetTiller.Core, the groups of the whole container and of
/// a credential domain, the removal by <c>RemoveDefaults</c> and the groups that go only with their own verb, a group that is contributed twice and one that shares a name with another, a group that throws while it is applied, and what a
/// contribution leaves alone.
/// </summary>
/// <remarks>
/// <para>
/// The groups of the tests put no registration into the collection: each one writes what it did into a list, so that the order and the number of the applications can be read, and the tests that look at the registrations and at the catalog
/// use a group that registers and records nothing.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DefaultGroupContributionTests
{
	private const string PACKAGE_CONTAINER = "package-container";

	private const string PACKAGE_DOMAIN = "package-domain";

	private const string PACKAGE_OWN_VERB = "package-own-verb";

	private const string LAB = "lab";

	private const string UNKEYED = "-";

	/// <summary>The groups that a package contributes in the tests, and what they did.</summary>
	private sealed class Package
	{
		/// <summary>Gets what the groups did, in order: <c>apply</c> or <c>remove</c>, the name of the group and the name of the builder, or <see cref="UNKEYED"/>.</summary>
		internal List<string> Events { get; } = [];

		/// <summary>Gets a value indicating whether the registration of the lease coordinator of NetTiller.Core was in the collection when a group of this package was applied.</summary>
		internal bool SawTheCoreLease { get; private set; }

		/// <summary>Makes a group of the whole container that has a remover.</summary>
		/// <param name="name">The name of the group.</param>
		/// <returns>The group.</returns>
		internal DefaultGroup Container(string name) => new(name, FeatureScope.Container, builder => Applied(name, builder), builder => Removed(name, builder));

		/// <summary>Makes a group of a credential domain that has a remover.</summary>
		/// <param name="name">The name of the group.</param>
		/// <returns>The group.</returns>
		internal DefaultGroup Domain(string name) => new(name, FeatureScope.Domain, builder => Applied(name, builder), builder => Removed(name, builder));

		/// <summary>Makes a group of the whole container that has no remover, so that only its own verb takes it out.</summary>
		/// <param name="name">The name of the group.</param>
		/// <returns>The group.</returns>
		internal DefaultGroup OwnVerbOnly(string name) => new(name, FeatureScope.Container, builder => Applied(name, builder));

		private void Applied(string name, INetTillerBuilder builder)
		{
			SawTheCoreLease |= builder.Services.Any(static descriptor => descriptor.ServiceType == typeof(IDeviceLeaseCoordinator));
			Events.Add("apply " + name + " " + (builder.Name ?? UNKEYED));
		}

		private void Removed(string name, INetTillerBuilder builder) => Events.Add("remove " + name + " " + (builder.Name ?? UNKEYED));
	}

	// The delegates of a group that is made again over the same delegates: they are static, so every group made from them is equal to the others.
	private static readonly Action<INetTillerBuilder> _sharedApply = static _ => { };

	private static readonly Action<INetTillerBuilder> _sharedRemove = static _ => { };

	private static DefaultGroup Silent(string name) => new(name, FeatureScope.Container, static _ => { });

	// A group made with lambdas that capture the arguments: each call makes new delegates, so the groups it makes are different groups, even with one name.
	private static DefaultGroup Capturing(string name, List<string> log) => new(name, FeatureScope.Container, builder => log.Add("apply " + name + " " + (builder.Name ?? UNKEYED)), builder => log.Add("remove " + name + " " + (builder.Name ?? UNKEYED)));

	private static FeatureCatalog CatalogOf(IServiceCollection services) => services.BuildServiceProvider().GetRequiredService<FeatureCatalog>();

	#region Before and after the first AddNetTiller

	/// <summary>
	/// Verifies that a group contributed before the first <c>AddNetTiller</c> is not applied by the contribution, that the first <c>AddNetTiller</c> applies it once, after the groups of NetTiller.Core, through a builder without a name, and
	/// that no later call, for the default domain or for a key, applies it again.
	/// </summary>
	[Fact]
	public void Contribute_BeforeTheFirstAddNetTiller_AppliesTheGroupOnceAfterTheGroupsOfTheCore()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		DefaultGroups.Contribute(services, package.Container(PACKAGE_CONTAINER));
		List<string> eventsBefore = [.. package.Events];

		// Act
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);
		_ = services.AddNetTiller();
		DefaultSet latch = DefaultSet.Find(services)!;

		// Assert
		Assert.Empty(eventsBefore);
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED], package.Events);
		Assert.True(package.SawTheCoreLease);
		Assert.Equal([.. DefaultGroups.Core.Select(static group => group.Name), PACKAGE_CONTAINER], latch.Groups.Select(static group => group.Name));
	}

	/// <summary>
	/// Verifies that a group of the whole container that is contributed after <c>AddNetTiller</c> is applied at once, through the builder of the default domain whatever the key of the call that came first, and that no later call applies it again.
	/// </summary>
	/// <param name="firstKey">The key of the <c>AddNetTiller</c> that came first, or <see langword="null"/> for the default domain.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void Contribute_AfterAddNetTiller_AppliesAContainerGroupAtOnceForTheDefaultBuilder(string? firstKey)
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		_ = services.AddNetTiller(serviceKey: firstKey);

		// Act
		DefaultGroups.Contribute(services, package.Container(PACKAGE_CONTAINER));
		List<string> eventsAtOnce = [.. package.Events];
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);

		// Assert
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED], eventsAtOnce);
		Assert.Equal(eventsAtOnce, package.Events);
		Assert.True(package.SawTheCoreLease);
	}

	/// <summary>
	/// Verifies that a group of a credential domain that is contributed after <c>AddNetTiller</c> is not applied by the contribution, and that it is applied once at the next <c>AddNetTiller</c> of each key, the default domain being one of them.
	/// </summary>
	[Fact]
	public void Contribute_AfterAddNetTiller_LeavesADomainGroupForTheNextCallOfEachKey()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		_ = services.AddNetTiller();

		// Act
		DefaultGroups.Contribute(services, package.Domain(PACKAGE_DOMAIN));
		List<string> eventsAtOnce = [.. package.Events];
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);
		_ = services.AddNetTiller(serviceKey: LAB);
		_ = services.AddNetTiller();

		// Assert
		Assert.Empty(eventsAtOnce);
		Assert.Equal(["apply " + PACKAGE_DOMAIN + " " + UNKEYED, "apply " + PACKAGE_DOMAIN + " " + LAB], package.Events);
	}

	/// <summary>
	/// Verifies that a group of a credential domain that is contributed before <c>AddNetTiller</c> is applied once for each key, and a group of the container once for the collection.
	/// </summary>
	[Fact]
	public void Contribute_BeforeAddNetTiller_AppliesADomainGroupOncePerKeyAndAContainerGroupOnce()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		DefaultGroups.Contribute(services, package.Domain(PACKAGE_DOMAIN));
		DefaultGroups.Contribute(services, package.Container(PACKAGE_CONTAINER));

		// Act
		_ = services.AddNetTiller(serviceKey: LAB);
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);

		// Assert
		Assert.Equal(
			[
				"apply " + PACKAGE_DOMAIN + " " + LAB,
				"apply " + PACKAGE_CONTAINER + " " + UNKEYED,
				"apply " + PACKAGE_DOMAIN + " " + UNKEYED,
			],
			package.Events);
	}

	#endregion

	#region RemoveDefaults and the own-verb groups

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> asks the removable groups of a package that were applied to remove themselves, the groups of the container and the groups of the credential domain of the builder, and never asks a group that has no remover.
	/// </summary>
	[Fact]
	public void RemoveDefaults_RemovesTheRemovableGroupsOfAPackage_AndLeavesTheGroupWithoutARemover()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		DefaultGroups.Contribute(services, package.Container(PACKAGE_CONTAINER));
		DefaultGroups.Contribute(services, package.Domain(PACKAGE_DOMAIN));
		DefaultGroups.Contribute(services, package.OwnVerbOnly(PACKAGE_OWN_VERB));
		INetTillerBuilder builder = services.AddNetTiller();
		List<string> applied = [.. package.Events];
		package.Events.Clear();

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED, "apply " + PACKAGE_DOMAIN + " " + UNKEYED, "apply " + PACKAGE_OWN_VERB + " " + UNKEYED], applied);
		Assert.Equal(["remove " + PACKAGE_CONTAINER + " " + UNKEYED, "remove " + PACKAGE_DOMAIN + " " + UNKEYED], package.Events);
	}

	/// <summary>
	/// Verifies that a removed group of a package stays out: after <c>RemoveDefaults</c>, a contribution of the same group again and any later <c>AddNetTiller</c>, for the default domain or for a key, apply nothing and remove nothing more.
	/// </summary>
	[Fact]
	public void AddNetTiller_AfterRemoveDefaults_NeverBringsAContributedGroupBack()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		DefaultGroup group = package.Container(PACKAGE_CONTAINER);
		INetTillerBuilder builder = services.AddNetTiller();
		DefaultGroups.Contribute(services, group);

		// Act
		_ = builder.RemoveDefaults();
		DefaultGroups.Contribute(services, group);
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);

		// Assert
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED, "remove " + PACKAGE_CONTAINER + " " + UNKEYED], package.Events);
	}

	/// <summary>
	/// Verifies that a group that was contributed before the first <c>AddNetTiller</c> and removed by <c>RemoveDefaults</c> stays out: no later <c>AddNetTiller</c>, for the default domain or for a key, applies it again.
	/// </summary>
	[Fact]
	public void AddNetTiller_AfterRemoveDefaults_NeverBringsBackAGroupContributedBeforeTheFirstCall()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		DefaultGroups.Contribute(services, package.Container(PACKAGE_CONTAINER));
		INetTillerBuilder builder = services.AddNetTiller();

		// Act
		_ = builder.RemoveDefaults();
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);

		// Assert
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED, "remove " + PACKAGE_CONTAINER + " " + UNKEYED], package.Events);
	}

	/// <summary>
	/// Verifies that a group that is contributed after <c>RemoveDefaults</c> is a new group: it is applied at once, and the next <c>RemoveDefaults</c> removes it.
	/// </summary>
	[Fact]
	public void Contribute_AfterRemoveDefaults_AppliesTheNewGroup_AndTheNextRemoveDefaultsRemovesIt()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		INetTillerBuilder builder = services.AddNetTiller().RemoveDefaults();

		// Act
		DefaultGroups.Contribute(services, package.Container(PACKAGE_CONTAINER));
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED, "remove " + PACKAGE_CONTAINER + " " + UNKEYED], package.Events);
	}

	/// <summary>
	/// Verifies that a group may contribute another group while it is applied: the inner group is applied once, at once, and the pass of the first <c>AddNetTiller</c> does not apply it a second time when it reaches it.
	/// </summary>
	[Fact]
	public void Contribute_FromTheApplyOfAGroup_AppliesTheInnerGroupOnce()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		DefaultGroup inner = package.Container("inner");
		DefaultGroup outer = new(
			"outer",
			FeatureScope.Container,
			builder =>
			{
				package.Events.Add("apply outer " + (builder.Name ?? UNKEYED));
				DefaultGroups.Contribute(builder.Services, inner);
			});
		DefaultGroups.Contribute(services, outer);

		// Act
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);

		// Assert
		Assert.Equal(["apply outer " + UNKEYED, "apply inner " + UNKEYED], package.Events);
		Assert.Equal(["outer", "inner"], DefaultSet.Find(services)!.Groups.Skip(DefaultGroups.Core.Count).Select(static group => group.Name));
	}

	#endregion

	#region A group that throws while it is applied

	/// <summary>
	/// Verifies that a group of the container that throws while it is applied by its contribution, after the first <c>AddNetTiller</c>, is not applied a second time: the exception reaches the caller of the contribution, and neither a later
	/// <c>AddNetTiller</c> nor the same contribution again applies it on top of what it had written.
	/// </summary>
	[Fact]
	public void Contribute_WhenTheApplyThrows_NeverAppliesItAgain()
	{
		// Arrange
		ServiceCollection services = new();
		int attempts = 0;
		DefaultGroup throwing = new("throws", FeatureScope.Container, _ =>
		{
			attempts++;
			throw new InvalidOperationException("The group failed.");
		});
		_ = services.AddNetTiller();

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => DefaultGroups.Contribute(services, throwing));
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);
		DefaultGroups.Contribute(services, throwing);

		// Assert
		Assert.Equal("The group failed.", failure.Message);
		Assert.Equal(1, attempts);
	}

	/// <summary>
	/// Verifies that a group that was contributed before the first <c>AddNetTiller</c> and throws while the first <c>AddNetTiller</c> applies it is not applied a second time by the next call, which applies the groups that come behind it.
	/// </summary>
	[Fact]
	public void Contribute_BeforeTheFirstAddNetTiller_WhenTheApplyThrows_NeverAppliesItAgain()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		int attempts = 0;
		DefaultGroup throwing = new("throws", FeatureScope.Container, _ =>
		{
			attempts++;
			throw new InvalidOperationException("The group failed.");
		});
		DefaultGroups.Contribute(services, throwing);
		DefaultGroups.Contribute(services, package.Container(PACKAGE_CONTAINER));

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => services.AddNetTiller());
		List<string> eventsAfterTheFailure = [.. package.Events];
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal("The group failed.", failure.Message);
		Assert.Equal(1, attempts);
		Assert.Empty(eventsAfterTheFailure);
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED], package.Events);
	}

	#endregion

	#region What a contribution leaves alone

	/// <summary>
	/// Verifies that a contribution adds nothing to the collection but the latch, which no service resolves: the registrations of a collection with a contributed group that registers nothing are the registrations of a plain <c>AddNetTiller</c>, and
	/// the catalog is the same.
	/// </summary>
	[Fact]
	public void Contribute_OfAGroupThatRegistersNothing_LeavesTheRegistrationsAndTheCatalogOfAPlainAddNetTiller()
	{
		// Arrange
		ServiceCollection plain = new();
		_ = plain.AddNetTiller();
		ServiceCollection withPackage = new();
		DefaultGroups.Contribute(withPackage, Silent(PACKAGE_CONTAINER));
		_ = withPackage.AddNetTiller();

		// Act
		FeatureCatalog plainCatalog = CatalogOf(plain);
		FeatureCatalog packageCatalog = CatalogOf(withPackage);

		// Assert
		Assert.Equal(RegistrationSet.Of(plain), RegistrationSet.Of(withPackage));
		Assert.Equal(plainCatalog.History, packageCatalog.History);
		Assert.Equal(plainCatalog.Effective, packageCatalog.Effective);
		Assert.Equal(plainCatalog.Findings, packageCatalog.Findings);
		Assert.Single(withPackage, static descriptor => descriptor.ServiceType == typeof(DefaultSet));
	}

	/// <summary>
	/// Verifies that a contribution before any <c>AddNetTiller</c> makes the latch and nothing else: no feature log and no catalog, which the first <c>AddNetTiller</c> still makes.
	/// </summary>
	[Fact]
	public void Contribute_BeforeAddNetTiller_MakesTheLatchOnly_AndWritesNothingToTheFeatureLog()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		DefaultGroups.Contribute(services, Silent(PACKAGE_CONTAINER));

		// Assert
		ServiceDescriptor latch = Assert.Single(services);
		Assert.Equal(typeof(DefaultSet), latch.ServiceType);
		Assert.Null(FeatureLog.Find(services));
	}

	#endregion
}
