// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Tests of <see cref="FailureClassifierChain"/> for a failure tree that holds an exception whose members throw when they are read, as an aggregate that was created without running its constructor (the shape an
/// object that a serializer left half built has): the descent below that exception ends, and the failure that is being reported is still classified.
/// </summary>
/// <remarks>
/// No exception that a constructor can build makes <see cref="AggregateException.InnerExceptions"/> or <see cref="Exception.InnerException"/> throw (neither can be overridden), so these tests are hostile-object tests: they pin a
/// defensive catch that only a corrupted object reaches, and they build that object without running its constructor. The first test states the premise, so that a runtime that stops throwing from such an object fails it
/// first and loudly.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FailureClassifierChainHostileTreeTests
{
	private static readonly FailureClassification _connectFailure = new(NetTillerFailureKind.ConnectFailed, IsRetriable: true, DeviceStateImpact.None);

	private static AggregateException Hostile() => (AggregateException)RuntimeHelpers.GetUninitializedObject(typeof(AggregateException));

	/// <summary>
	/// Verifies the premise of the other tests: the members of the aggregate that was created without its constructor throw when the tree is read.
	/// </summary>
	[Fact]
	public void HostileAggregate_WhenItsInnerExceptionsAreRead_Throws()
	{
		// Arrange
		AggregateException hostile = Hostile();

		// Act
		Exception? failure = Record.Exception(() => hostile.InnerExceptions.Count);

		// Assert
		Assert.NotNull(failure);
	}

	/// <summary>
	/// Verifies that a failure whose members throw when the tree is read is still classified by the classifiers, and that reading it does not replace the failure with another one.
	/// </summary>
	[Fact]
	public void ClassifyTree_WhenTheRootCannotBeDescended_ClassifiesTheRootAndDoesNotThrow()
	{
		// Arrange
		FailureClassifierChain chain = new([new AggregateClassifier(_connectFailure)]);
		AggregateException hostile = Hostile();

		// Act
		FailureClassification? classification = null;
		Exception? failure = Record.Exception(() => classification = chain.ClassifyTree(hostile));

		// Assert
		Assert.Null(failure);
		Assert.Equal(_connectFailure, classification);
	}

	/// <summary>
	/// Verifies that the descent ends below the exception that cannot be read and goes on with its siblings: an exception of NetTiller that the same aggregate holds still classifies itself, whatever the classifiers claim.
	/// </summary>
	[Fact]
	public void ClassifyTree_WhenASiblingCannotBeDescended_StillFindsTheExceptionOfNetTiller()
	{
		// Arrange
		FailureClassifierChain chain = new([new AggregateClassifier(_connectFailure)]);
		AggregateException tree = new(Hostile(), new DeviceAuthenticationException("denied"));

		// Act
		FailureClassification? classification = chain.ClassifyTree(tree);

		// Assert
		Assert.Equal(new FailureClassification(NetTillerFailureKind.AuthenticationFailed, IsRetriable: false, DeviceStateImpact.None), classification);
	}

	private sealed class AggregateClassifier(FailureClassification answer) : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => exception is AggregateException ? answer : null;
	}
}
