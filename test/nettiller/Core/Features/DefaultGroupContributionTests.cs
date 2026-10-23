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
public sealed class DefaultGroupContributionTests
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

	#region The same group and the same name

	/// <summary>
	/// Verifies that contributing the same group again, which a package does when its registration method is called twice, changes nothing: the group stays in the set once and is applied once, whether the repeat comes before or after the first <c>AddNetTiller</c>.
	/// </summary>
	[Fact]
	public void Contribute_TheSameGroupAgain_ChangesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		DefaultGroup group = package.Container(PACKAGE_CONTAINER);
		DefaultGroups.Contribute(services, group);
		DefaultGroups.Contribute(services, group);

		// Act
		_ = services.AddNetTiller();
		DefaultGroups.Contribute(services, group);
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED], package.Events);
		Assert.Single(DefaultSet.Find(services)!.Groups, static group => group.Name == PACKAGE_CONTAINER);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(DefaultSet));
	}

	/// <summary>
	/// Verifies that a group that is equal to the one the set has, but is another object (a copy of it, which is what a registration method that makes its group anew over the same delegates contributes), changes nothing: the first group stays, and
	/// it is applied once.
	/// </summary>
	[Fact]
	public void Contribute_AnEqualButDistinctGroup_ChangesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		DefaultGroup group = package.Container(PACKAGE_CONTAINER);
		DefaultGroup copy = group with { };
		DefaultGroups.Contribute(services, group);
		_ = services.AddNetTiller();

		// Act
		DefaultGroups.Contribute(services, copy);
		_ = services.AddNetTiller();

		// Assert
		Assert.NotSame(group, copy);
		Assert.Equal(group, copy);
		Assert.Same(group, Assert.Single(DefaultSet.Find(services)!.Groups, static candidate => candidate.Name == PACKAGE_CONTAINER));
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED], package.Events);
	}

	/// <summary>
	/// Verifies that a second group that is made over the same static delegates, with the same name and scope, is the same group by the equality of the record: contributing it changes nothing, before and after the first <c>AddNetTiller</c>, and it
	/// does not throw.
	/// </summary>
	[Fact]
	public void Contribute_AGroupMadeAgainOverTheSameStaticDelegates_IsTheSameGroup_AndChangesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		DefaultGroup first = new("shared", FeatureScope.Domain, _sharedApply, _sharedRemove);
		DefaultGroup second = new("shared", FeatureScope.Domain, _sharedApply, _sharedRemove);
		DefaultGroups.Contribute(services, first);

		// Act
		Exception? beforeFailure = Record.Exception(() => DefaultGroups.Contribute(services, second));
		_ = services.AddNetTiller();
		Exception? afterFailure = Record.Exception(() => DefaultGroups.Contribute(services, second));

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(first, second);
		Assert.Null(beforeFailure);
		Assert.Null(afterFailure);
		Assert.Same(first, Assert.Single(DefaultSet.Find(services)!.Groups, static candidate => candidate.Name == "shared"));
	}

	/// <summary>
	/// Verifies that a group that is made anew, with a lambda that captures state, on every call is a different group even when its name is the same: the second contribution is refused with an <see cref="ArgumentException"/> for the parameter
	/// <c>group</c> whose message tells to keep the group in a static field or property, and the first group is the one that is applied.
	/// </summary>
	[Fact]
	public void Contribute_AGroupMadeAnewWithACapturingLambdaOnEachCall_IsADifferentGroup_AndThrowsWithTheHint()
	{
		// Arrange
		ServiceCollection services = new();
		List<string> log = [];
		DefaultGroup first = Capturing("capturing", log);
		DefaultGroup second = Capturing("capturing", log);
		DefaultGroups.Contribute(services, first);

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => DefaultGroups.Contribute(services, second));
		_ = services.AddNetTiller();

		// Assert
		Assert.NotEqual(first, second);
		Assert.Equal("group", failure.ParamName);
		Assert.Contains("Two default groups have the same name.", failure.Message, StringComparison.Ordinal);
		Assert.Contains("static field or property", failure.Message, StringComparison.Ordinal);
		Assert.Same(first, Assert.Single(DefaultSet.Find(services)!.Groups, static candidate => candidate.Name == "capturing"));
		Assert.Equal(["apply capturing " + UNKEYED], log);
	}

	/// <summary>
	/// Verifies that a different group with a name that the set has already is refused with an <see cref="ArgumentException"/> for the parameter <c>group</c>, whether the name is a package's or one of NetTiller.Core, that the set is unchanged, that
	/// the group that held the name is the one that is applied, and that the refused group is never applied.
	/// </summary>
	/// <param name="name">The name that the refused group has.</param>
	[Theory]
	[InlineData(PACKAGE_CONTAINER)]
	[InlineData("signature-detector")]
	[InlineData("built-in-redaction-rules")]
	public void Contribute_ADifferentGroupWithANameThatTheSetHas_Throws_AndChangesNothing(string name)
	{
		// Arrange
		ServiceCollection services = new();
		Package package = new();
		Package refused = new();
		DefaultGroups.Contribute(services, package.Container(PACKAGE_CONTAINER));
		string[] namesBefore = [.. DefaultSet.Find(services)!.Groups.Select(static group => group.Name)];

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => DefaultGroups.Contribute(services, refused.Domain(name)));
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal("group", failure.ParamName);
		Assert.Equal(namesBefore, DefaultSet.Find(services)!.Groups.Select(static group => group.Name));
		Assert.Equal(["apply " + PACKAGE_CONTAINER + " " + UNKEYED], package.Events);
		Assert.Empty(refused.Events);
	}

	/// <summary>
	/// Verifies that a group that cannot be applied is refused with the exception of its defect, of exactly that type, for the parameter that holds the defect: a missing group, name or applier is an <see cref="ArgumentNullException"/>, a blank
	/// name an <see cref="ArgumentException"/> and a scope that is no member an <see cref="ArgumentOutOfRangeException"/>. A refused contribution leaves the collection as it was: no latch is made for it.
	/// </summary>
	/// <param name="problem">Which defect the group has.</param>
	/// <param name="exceptionType">The exact type of the exception.</param>
	/// <param name="parameterName">The name of the parameter that the exception names.</param>
	[Theory]
	[InlineData("blank", typeof(ArgumentException), "group.Name")]
	[InlineData("null-name", typeof(ArgumentNullException), "group.Name")]
	[InlineData("no-apply", typeof(ArgumentNullException), "group.Apply")]
	[InlineData("no-scope", typeof(ArgumentOutOfRangeException), "group")]
	[InlineData("null-group", typeof(ArgumentNullException), "group")]
	public void Contribute_WithAGroupThatCannotBeApplied_Throws_AndLeavesTheCollectionAlone(string problem, Type exceptionType, string parameterName)
	{
		// Arrange
		ServiceCollection services = new();
		DefaultGroup valid = Silent("valid");
		DefaultGroup? group = problem switch
		{
			"blank" => valid with { Name = " " },
			"null-name" => valid with { Name = null! },
			"no-apply" => valid with { Apply = null! },
			"no-scope" => valid with { Scope = (FeatureScope)99 },
			_ => null,
		};

		// Act
		ArgumentException failure = Assert.ThrowsAny<ArgumentException>(() => DefaultGroups.Contribute(services, group!));

		// Assert
		Assert.Equal(exceptionType, failure.GetType());
		Assert.Equal(parameterName, failure.ParamName);
		Assert.Empty(services);
	}

	/// <summary>
	/// Verifies that a contribution without a service collection is refused with an <see cref="ArgumentNullException"/> for the parameter <c>services</c>.
	/// </summary>
	[Fact]
	public void Contribute_WithoutAServiceCollection_Throws()
	{
		// Arrange
		DefaultGroup group = Silent("valid");

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => DefaultGroups.Contribute(null!, group));

		// Assert
		Assert.Equal("services", failure.ParamName);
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
