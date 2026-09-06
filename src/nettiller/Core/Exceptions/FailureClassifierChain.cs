// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The classifiers of failures that were registered for a container, asked in registration order.
/// </summary>
/// <remarks>
/// <para>
/// <c>AddNetTiller</c> registers one chain per container, over the <see cref="IFailureClassifier"/> registrations in their order (<see cref="FailureClassifierBuilderExtensions"/>). The first classifier that
/// returns a classification decides; one that returns <see langword="null"/>, or throws, leaves the exception to the next one, because a failure is being reported while the chain runs and a classifier must never replace it.
/// The chain is itself an <see cref="IFailureClassifier"/>, so a consumer takes one object and does not care how many classifiers there are. It never classifies an exception of NetTiller: those classify themselves,
/// from the table of the library, which is the fallback for everything that no classifier knows.
/// </para>
/// </remarks>
public sealed class FailureClassifierChain : IFailureClassifier
{
	private const int MAX_TREE_SIZE = 64;

	private readonly IFailureClassifier[] _classifiers;

	/// <summary>Initializes a new instance of the <see cref="FailureClassifierChain"/> class.</summary>
	/// <param name="classifiers">The classifiers, in the order they are asked.</param>
	/// <exception cref="ArgumentNullException"><paramref name="classifiers"/> is <see langword="null"/>.</exception>
	public FailureClassifierChain(IEnumerable<IFailureClassifier> classifiers)
	{
		ArgumentNullException.ThrowIfNull(classifiers);

		_classifiers = [.. classifiers];
	}


	/// <summary>Classifies an exception that is not an exception of NetTiller.</summary>
	/// <param name="exception">The exception.</param>
	/// <returns>The classification of the first classifier that knows the exception; <see langword="null"/> when none does, and always for a <see cref="NetTillerException"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	public FailureClassification? Classify(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		if (exception is NetTillerException)
		{
			return null;
		}

		foreach (IFailureClassifier classifier in _classifiers)
		{
			if (Ask(classifier, exception) is { } classification)
			{
				return classification;
			}
		}

		return null;
	}

	/// <summary>Classifies a failure that may hold other failures, the way the first failure of NetTiller in it would be classified.</summary>
	/// <param name="exception">The failure.</param>
	/// <returns>The classification of the first exception of NetTiller in the tree, which classifies itself; when there is none, the classification that the classifiers give the first exception of the tree they know; <see langword="null"/> when there is none.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The tree is the exception, its inner exception and the members of an aggregate, depth first, outermost first, cut off after 64 exceptions so that a cyclic or hostile chain cannot hang the caller, and an exception whose
	/// properties throw ends the descent below it. The exception of NetTiller is looked for first, in the whole tree, as <see cref="DeviceExceptionSanitizer.Describe"/> looks for it, so a classifier that claims the foreign
	/// exception around a failure of the library (a rejected login in a wrapper) cannot change what the library says about that failure.
	/// </remarks>
	public FailureClassification? ClassifyTree(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		List<Exception> tree = Descend(exception);
		foreach (Exception current in tree)
		{
			if (current is NetTillerException netTiller)
			{
				return new FailureClassification(netTiller.FailureKind, netTiller.IsRetriable, netTiller.DeviceStateImpact);
			}
		}

		foreach (Exception current in tree)
		{
			if (Classify(current) is { } classification)
			{
				return classification;
			}
		}

		return null;
	}

	private static List<Exception> Descend(Exception root)
	{
		List<Exception> tree = [];
		Stack<Exception> pending = new();
		pending.Push(root);
		while (tree.Count < MAX_TREE_SIZE && pending.TryPop(out Exception? current))
		{
			tree.Add(current);
			PushInner(current, pending);
		}

		return tree;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failure is being reported while the chain runs: a classifier that throws must not replace it.")]
	private static FailureClassification? Ask(IFailureClassifier classifier, Exception exception)
	{
		try
		{
			return classifier.Classify(exception);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return null;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A hostile exception whose properties throw must not replace the failure that is being classified.")]
	private static void PushInner(Exception exception, Stack<Exception> pending)
	{
		try
		{
			if (exception is AggregateException aggregate)
			{
				for (int index = aggregate.InnerExceptions.Count - 1; index >= 0; index--)
				{
					pending.Push(aggregate.InnerExceptions[index]);
				}
			}
			else if (exception.InnerException is { } inner)
			{
				pending.Push(inner);
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}
}
