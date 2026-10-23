// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that the transport primitives of the core (the inbox, the bounded closer, the disposal sequence and the start-bounded file transfer
/// contract) are part of the public surface, so that a transport package written by a third party uses exactly what the SSH and Telnet packages use,
/// and that the core grants no internals to a wire protocol.
/// </summary>
/// <remarks>
/// The public members are pinned by name on purpose: a member that only the core or its tests use (a counter, a test hook) stays internal, and
/// widening the surface later is not a breaking change while narrowing it is.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportPrimitivesSurfaceTests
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

	/// <summary>
	/// Verifies that each transport primitive is a public type, exported from the assembly of the core.
	/// </summary>
	/// <param name="type">The primitive.</param>
	[Theory]
	[InlineData(typeof(TransportInbox))]
	[InlineData(typeof(BoundedCloser))]
	[InlineData(typeof(DisposalSequence))]
	[InlineData(typeof(IStartBoundedFileTransferProvider))]
	public void TransportPrimitive_IsPublicAndExported(Type type)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(type);

		// Act
		bool exported = _core.GetExportedTypes().Contains(type);

		// Assert
		Assert.True(type.IsPublic);
		Assert.True(exported);
		Assert.Equal("GoldBull.NetTiller.Core." + (type.IsInterface ? "Files" : "Transport"), type.Namespace);
	}

	/// <summary>
	/// Verifies that the classes among the primitives stay sealed: a transport composes them, it does not derive from them.
	/// </summary>
	/// <param name="type">The primitive class.</param>
	[Theory]
	[InlineData(typeof(TransportInbox))]
	[InlineData(typeof(BoundedCloser))]
	[InlineData(typeof(DisposalSequence))]
	public void TransportPrimitiveClass_IsSealed(Type type)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(type);

		// Act and Assert
		Assert.True(type.IsSealed);
		Assert.False(type.IsAbstract);
	}

	/// <summary>
	/// Verifies the public members of the inbox: what a receive loop and a reader need, and nothing that only the core or its tests use.
	/// </summary>
	[Fact]
	public void TransportInbox_PublicMembers_AreTheOnesATransportNeeds()
	{
		// Act
		string[] members = PublicMemberNames(typeof(TransportInbox));

		// Assert
		Assert.Equal([".ctor", "Complete", "IsOverflowed", "Push", "ReadAvailable", "WaitForDataAsync"], members);
	}

	/// <summary>
	/// Verifies the public members of the bounded closer: one public constructor and the two bounded runs; the connection-options constructor, the counters and the
	/// detached run stay internal.
	/// </summary>
	[Fact]
	public void BoundedCloser_PublicMembers_AreTheBoundedRunsAndOneConstructor()
	{
		// Act
		string[] members = PublicMemberNames(typeof(BoundedCloser));
		ConstructorInfo[] publicConstructors = typeof(BoundedCloser).GetConstructors(BindingFlags.Instance | BindingFlags.Public);

		// Assert
		Assert.Equal([".ctor", "RunAsync", "RunAsync"], members);
		Assert.Equal(7, Assert.Single(publicConstructors).GetParameters().Length);
	}

	/// <summary>
	/// Verifies the public members of the disposal sequence.
	/// </summary>
	[Fact]
	public void DisposalSequence_PublicMembers_AreTheWalkAndTheForceClose()
	{
		// Act
		string[] members = PublicMemberNames(typeof(DisposalSequence));

		// Assert
		Assert.Equal([".ctor", "DisposeInOrder", "ForceCloseRemaining"], members);
	}

	/// <summary>
	/// Verifies that the start-bounded file transfer contract is an interface over the public file transfer contract and declares the one bounded transfer.
	/// </summary>
	[Fact]
	public void StartBoundedFileTransferProvider_IsAPublicExtensionOfTheFileTransferContract()
	{
		// Act
		string[] members = PublicMemberNames(typeof(IStartBoundedFileTransferProvider));

		// Assert
		Assert.True(typeof(IFileTransferProvider).IsAssignableFrom(typeof(IStartBoundedFileTransferProvider)));
		Assert.Equal(["TransferAsync"], members);
	}

	/// <summary>
	/// Verifies that the SSH host-key pin lookup is not part of the core: it belongs to the SSH package, and the core keeps no word of one wire protocol.
	/// </summary>
	[Fact]
	public void HostKeyPins_IsNotAType_OfTheCore()
	{
		// Act
		Type? pins = _core.GetType("GoldBull.NetTiller.Core.Transport.HostKeyPins");

		// Assert
		Assert.Null(pins);
	}

	/// <summary>
	/// Verifies that the core grants its internals to no wire protocol and to no test project of one: first-party and third-party transports use the same public surface.
	/// </summary>
	[Fact]
	public void TheCore_GrantsNoInternals_ToAWireProtocolOrItsTests()
	{
		// Act
		string[] grants =
		[
			.. _core.GetCustomAttributes<InternalsVisibleToAttribute>()
				.Select(static attribute => attribute.AssemblyName)
				.Where(static name => name.Contains(".Protocol.", StringComparison.Ordinal)),
		];

		// Assert
		Assert.Empty(grants);
	}
}
