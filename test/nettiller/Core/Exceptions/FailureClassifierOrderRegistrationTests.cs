// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Tests of <see cref="FailureClassifierBuilderExtensions.UpdateFailureClassifierOrder"/> for a container whose classifiers were not all registered by the verbs: a host that registered a classifier instance or a
/// factory itself shares the collection, and the order verb must neither lose nor reorder what it cannot identify.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FailureClassifierOrderRegistrationTests
{
	private static List<Type> Order(IServiceProvider provider) => [.. provider.GetServices<IFailureClassifier>().Select(static classifier => classifier.GetType())];

	/// <summary>
	/// Verifies that a classifier the host registered as an instance is kept: the listed classifier moves to the front, and the instance keeps its place ahead of the classifier that was registered after it.
	/// </summary>
	[Fact]
	public void UpdateFailureClassifierOrder_WithAClassifierRegisteredAsAnInstance_KeepsItBehindTheListedOnes()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<IFailureClassifier>(new InstanceClassifier());
		_ = services.AddNetTillerWithDefaultDrivers().AddFailureClassifier<FirstClassifier>().AddFailureClassifier<SecondClassifier>().UpdateFailureClassifierOrder(typeof(SecondClassifier));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		List<Type> order = Order(provider);
		FailureClassification? classification = provider.GetRequiredService<FailureClassifierChain>().Classify(new InvalidOperationException());

		// Assert
		Assert.Equal([typeof(SecondClassifier), typeof(InstanceClassifier), typeof(FirstClassifier)], order);
		Assert.Equal(NetTillerFailureKind.ReadFailed, classification?.Kind);
	}

	/// <summary>
	/// Verifies that a classifier the host registered with a factory is kept: the container cannot tell its type before creating it, so it is never listed and follows the listed classifiers in its place among the others.
	/// </summary>
	[Fact]
	public void UpdateFailureClassifierOrder_WithAClassifierRegisteredByAFactory_KeepsItBehindTheListedOnes()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<IFailureClassifier>(static _ => new FactoryClassifier());
		_ = services.AddNetTillerWithDefaultDrivers().AddFailureClassifier<FirstClassifier>().AddFailureClassifier<SecondClassifier>().UpdateFailureClassifierOrder(typeof(SecondClassifier));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		List<Type> order = Order(provider);
		FailureClassification? classification = provider.GetRequiredService<FailureClassifierChain>().Classify(new InvalidOperationException());

		// Assert
		Assert.Equal([typeof(SecondClassifier), typeof(FactoryClassifier), typeof(FirstClassifier)], order);
		Assert.Equal(NetTillerFailureKind.ReadFailed, classification?.Kind);
	}

	/// <summary>
	/// Verifies that listing the classifiers of the verbs does not disturb a classifier registered by the host as an instance and one registered with a factory: both stay behind the listed ones, in their registration order.
	/// </summary>
	[Fact]
	public void UpdateFailureClassifierOrder_WithAnInstanceAndAFactoryRegistered_KeepsBothInRegistrationOrderBehindTheListedOnes()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<IFailureClassifier>(static _ => new FactoryClassifier());
		services.AddSingleton<IFailureClassifier>(new InstanceClassifier());
		_ = services.AddNetTillerWithDefaultDrivers().AddFailureClassifier<FirstClassifier>().AddFailureClassifier<SecondClassifier>().UpdateFailureClassifierOrder(typeof(SecondClassifier), typeof(FirstClassifier));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		List<Type> order = Order(provider);

		// Assert
		Assert.Equal([typeof(SecondClassifier), typeof(FirstClassifier), typeof(FactoryClassifier), typeof(InstanceClassifier)], order);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class FirstClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => exception is InvalidOperationException ? new FailureClassification(NetTillerFailureKind.ConnectFailed, IsRetriable: true, DeviceStateImpact.None) : null;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class SecondClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => exception is InvalidOperationException ? new FailureClassification(NetTillerFailureKind.ReadFailed, IsRetriable: true, DeviceStateImpact.Unknown) : null;
	}

	private sealed class InstanceClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => null;
	}

	private sealed class FactoryClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => null;
	}
}
