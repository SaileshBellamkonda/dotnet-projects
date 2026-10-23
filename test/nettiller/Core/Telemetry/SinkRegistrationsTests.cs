// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="SinkRegistrations"/>: a verb finds what a service collection already holds of a kind of sink, policy or hook by its implementation type and service key, and removes it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SinkRegistrationsTests
{
	/// <summary>
	/// Verifies that a registration by type and a registration by instance are both taken for the type, and that an empty collection holds nothing.
	/// </summary>
	[Fact]
	public void Holds_FindsARegistrationByTypeAndByInstance()
	{
		// Arrange
		ServiceCollection empty = new();
		ServiceCollection byType = new();
		_ = byType.AddSingleton<ICommandPolicy, AllowingPolicy>();
		ServiceCollection byInstance = new();
		_ = byInstance.AddSingleton<ICommandPolicy>(new AllowingPolicy());

		// Act
		bool inEmpty = SinkRegistrations.Holds(empty, typeof(ICommandPolicy), serviceKey: null, typeof(AllowingPolicy));
		bool inByType = SinkRegistrations.Holds(byType, typeof(ICommandPolicy), serviceKey: null, typeof(AllowingPolicy));
		bool inByInstance = SinkRegistrations.Holds(byInstance, typeof(ICommandPolicy), serviceKey: null, typeof(AllowingPolicy));

		// Assert
		Assert.False(inEmpty);
		Assert.True(inByType);
		Assert.True(inByInstance);
	}

	/// <summary>
	/// Verifies that a registration whose type cannot be told without running it, a factory, is not taken for any type, and that a registration of another service key is not taken for the key that is asked about.
	/// </summary>
	[Fact]
	public void Holds_IgnoresAFactoryAndAnotherServiceKey()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<ICommandPolicy>(static _ => new AllowingPolicy());
		_ = services.AddKeyedSingleton<ICommandPolicy, AllowingPolicy>("lab");

		// Act
		bool withoutKey = SinkRegistrations.Holds(services, typeof(ICommandPolicy), serviceKey: null, typeof(AllowingPolicy));
		bool forLab = SinkRegistrations.Holds(services, typeof(ICommandPolicy), "lab", typeof(AllowingPolicy));
		bool forOther = SinkRegistrations.Holds(services, typeof(ICommandPolicy), "other", typeof(AllowingPolicy));

		// Assert
		Assert.False(withoutKey);
		Assert.True(forLab);
		Assert.False(forOther);
	}

	/// <summary>
	/// Verifies that the removal drops every registration of the type for the key, and only those, and tells whether it removed any.
	/// </summary>
	[Fact]
	public void RemoveAll_DropsEveryRegistrationOfTheTypeForTheKeyAndNothingElse()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<ICommandPolicy, AllowingPolicy>();
		_ = services.AddSingleton<ICommandPolicy>(new AllowingPolicy());
		_ = services.AddKeyedSingleton<ICommandPolicy, AllowingPolicy>("lab");
		_ = services.AddSingleton<IActorProvider, NobodyProvider>();

		// Act
		bool removed = SinkRegistrations.RemoveAll(services, typeof(ICommandPolicy), serviceKey: null, typeof(AllowingPolicy));
		bool removedAgain = SinkRegistrations.RemoveAll(services, typeof(ICommandPolicy), serviceKey: null, typeof(AllowingPolicy));

		// Assert
		Assert.True(removed);
		Assert.False(removedAgain);
		Assert.Equal(2, services.Count);
		Assert.True(SinkRegistrations.Holds(services, typeof(ICommandPolicy), "lab", typeof(AllowingPolicy)));
		Assert.Contains(services, static descriptor => descriptor.ServiceType == typeof(IActorProvider));
	}

	/// <summary>
	/// Verifies that a missing argument is refused with the name of the parameter.
	/// </summary>
	[Fact]
	public void Holds_AndRemoveAll_WithAMissingArgument_Throw()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		ArgumentNullException holdsServices = Assert.Throws<ArgumentNullException>(() => SinkRegistrations.Holds(null!, typeof(ICommandPolicy), serviceKey: null, typeof(AllowingPolicy)));
		ArgumentNullException holdsType = Assert.Throws<ArgumentNullException>(() => SinkRegistrations.Holds(services, null!, serviceKey: null, typeof(AllowingPolicy)));
		ArgumentNullException removeImplementation = Assert.Throws<ArgumentNullException>(() => SinkRegistrations.RemoveAll(services, typeof(ICommandPolicy), serviceKey: null, null!));

		// Assert
		Assert.Equal("services", holdsServices.ParamName);
		Assert.Equal("serviceType", holdsType.ParamName);
		Assert.Equal("implementation", removeImplementation.ParamName);
	}

	// A command policy that allows every command.
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container, or only its type is read.")]
	private sealed class AllowingPolicy : ICommandPolicy
	{
		public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands) => CommandPolicyDecision.Allow();
	}

	// An actor provider that knows nobody.
	[SuppressMessage("Performance", "CA1812", Justification = "Only the type is read.")]
	private sealed class NobodyProvider : IActorProvider
	{
		public OperationActor? GetActor() => null;
	}
}
