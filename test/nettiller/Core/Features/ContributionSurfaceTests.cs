// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests that the contribution of work to an engine is part of the public surface, so that a package written by a third party registers its names the way the first-party packages do, and that what only the core needs stays out of it:
/// the ledgers, their keys and the helpers that check one value of the policy.
/// </summary>
/// <remarks>
/// <para>
/// The public members are pinned by name, parameter and type on purpose: the surface is the one set of members a package needs, widening it later is not a breaking change while narrowing it is, and a member that a later change makes
/// public fails the test of its type, so the change has to update the pin on purpose.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContributionSurfaceTests
{
	private const BindingFlags DECLARED_PUBLIC = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly;

	private static readonly Assembly _core = typeof(NetTillerClient).Assembly;

	private static string[] PublicMemberNames(Type type) =>
		[
			.. type.GetMembers(DECLARED_PUBLIC)
				.Where(static member => member is ConstructorInfo
					|| (member is MethodInfo method && !method.IsSpecialName)
					|| member is PropertyInfo
					|| member is FieldInfo
					|| member is EventInfo)
				.Select(static member => member.Name)
				.Order(StringComparer.Ordinal),
		];

	private static MethodInfo PublicMethod(Type type, string name) => Assert.Single(type.GetMethods(DECLARED_PUBLIC), method => method.Name == name);

	/// <summary>
	/// Verifies that each of the three types is public and exported from the assembly of the core, in the namespace of its folder.
	/// </summary>
	/// <param name="type">The type.</param>
	[Theory]
	[InlineData(typeof(ContributedNames))]
	[InlineData(typeof(Contributions))]
	[InlineData(typeof(ContributionKind))]
	public void ContributionType_IsPublicAndExported(Type type)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(type);

		// Act
		bool exported = _core.GetExportedTypes().Contains(type);

		// Assert
		Assert.True(exported);
		Assert.True(type.IsPublic);
		Assert.Equal("GoldBull.NetTiller.Core.Features", type.Namespace);
	}

	/// <summary>
	/// Verifies that the name policy and the registration are static classes, so that a package calls them and neither derives from them nor makes one.
	/// </summary>
	/// <param name="type">The class.</param>
	[Theory]
	[InlineData(typeof(ContributedNames))]
	[InlineData(typeof(Contributions))]
	public void ContributionClass_IsStatic(Type type)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(type);

		// Act and Assert
		Assert.True(type.IsAbstract && type.IsSealed);
	}

	/// <summary>
	/// Verifies the public members of the name policy: the four a package calls, and nothing that only the registration needs (the check of a pack, of the key of a domain, the text of a problem).
	/// </summary>
	[Fact]
	public void ContributedNames_PublicMembers_AreTheFourOfThePolicy()
	{
		// Act
		string[] members = PublicMemberNames(typeof(ContributedNames));

		// Assert
		Assert.Equal(["FinalName", "IsReservedPack", "OperationFor", "Validate"], members);
	}

	/// <summary>
	/// Verifies the signatures of the public members of the name policy: names, types and the list of problems that the policy returns, read-only.
	/// </summary>
	[Fact]
	public void ContributedNames_PublicMembers_HaveTheSignaturesOfThePolicy()
	{
		// Arrange
		MethodInfo validate = PublicMethod(typeof(ContributedNames), "Validate");
		MethodInfo isReservedPack = PublicMethod(typeof(ContributedNames), "IsReservedPack");
		MethodInfo finalName = PublicMethod(typeof(ContributedNames), "FinalName");
		MethodInfo operationFor = PublicMethod(typeof(ContributedNames), "OperationFor");

		// Assert
		Assert.Equal(typeof(IReadOnlyList<string>), validate.ReturnType);
		Assert.Equal([("pack", typeof(string)), ("name", typeof(string)), ("version", typeof(string))], validate.GetParameters().Select(static parameter => (parameter.Name!, parameter.ParameterType)));
		Assert.Equal(typeof(bool), isReservedPack.ReturnType);
		Assert.Equal([("pack", typeof(string))], isReservedPack.GetParameters().Select(static parameter => (parameter.Name!, parameter.ParameterType)));
		Assert.Equal(typeof(string), finalName.ReturnType);
		Assert.Equal([("serviceKey", typeof(string)), ("name", typeof(string))], finalName.GetParameters().Select(static parameter => (parameter.Name!, parameter.ParameterType)));
		Assert.Equal(typeof(string), operationFor.ReturnType);
		Assert.Equal([("name", typeof(string))], operationFor.GetParameters().Select(static parameter => (parameter.Name!, parameter.ParameterType)));
	}

	/// <summary>
	/// Verifies that the registration has one public member, <c>TryRegister</c>, and that the ledgers it keeps are not a type of the public surface.
	/// </summary>
	[Fact]
	public void Contributions_PublicMembers_AreTheRegistrationOnly()
	{
		// Act
		string[] members = PublicMemberNames(typeof(Contributions));
		Type[] nested = typeof(Contributions).GetNestedTypes(BindingFlags.Public);

		// Assert
		Assert.Equal(["TryRegister"], members);
		Assert.Empty(nested);
	}

	/// <summary>
	/// Verifies the signature of the registration: a plain static method that returns whether it registered, and not an extension method, because an extension method on a service collection reads as a verb of a package and is not one.
	/// </summary>
	[Fact]
	public void Contributions_TryRegister_IsAPlainStaticMethodWithTheNineParameters()
	{
		// Arrange
		MethodInfo tryRegister = PublicMethod(typeof(Contributions), "TryRegister");

		// Act
		bool isExtension = tryRegister.IsDefined(typeof(ExtensionAttribute), inherit: false);

		// Assert
		Assert.False(isExtension);
		Assert.Equal(typeof(bool), tryRegister.ReturnType);
		Assert.Equal(
			[
				("services", typeof(IServiceCollection)),
				("scope", typeof(object)),
				("kind", typeof(ContributionKind)),
				("pack", typeof(string)),
				("owner", typeof(string)),
				("credentialDomain", typeof(string)),
				("contract", typeof(Type)),
				("names", typeof(IReadOnlyList<(string Name, string Version)>)),
				("register", typeof(Action)),
			],
			tryRegister.GetParameters().Select(static parameter => (parameter.Name!, parameter.ParameterType)));
		Assert.All(tryRegister.GetParameters(), static parameter => Assert.False(parameter.HasDefaultValue));
	}

	/// <summary>
	/// Verifies the kinds, their order and their values: the members are only added to, so a package that stored a value reads it back as the same kind.
	/// </summary>
	[Fact]
	public void ContributionKind_Members_AreTheFourKindsInOrder()
	{
		// Act
		string[] names = Enum.GetNames<ContributionKind>();
		int[] values = [.. Enum.GetValues<ContributionKind>().Select(static kind => (int)kind)];

		// Assert
		Assert.Equal(["Step", "Workflow", "Activity", "Orchestration"], names);
		Assert.Equal([0, 1, 2, 3], values);
		Assert.Equal(typeof(int), Enum.GetUnderlyingType(typeof(ContributionKind)));
	}

	/// <summary>
	/// Verifies that the three types, by their exact names, are exported by the folder, and that no type named for a ledger is exported next to them: no ledger or helper of the contribution is public.
	/// </summary>
	[Fact]
	public void TheCore_ExportsTheThreeContributionTypes_AndNoLedgerType()
	{
		// Arrange
		string[] expected = ["ContributedNames", "ContributionKind", "Contributions"];

		// Act
		string[] exported =
		[
			.. _core.GetExportedTypes()
				.Where(type => type.Namespace == "GoldBull.NetTiller.Core.Features"
					&& (expected.Contains(type.Name, StringComparer.Ordinal) || type.Name.Contains("Ledger", StringComparison.Ordinal)))
				.Select(static type => type.Name)
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(expected, exported);
	}
}
