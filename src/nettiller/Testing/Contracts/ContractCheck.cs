// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The assertions of the scenario sets: each states a clause of a contract and throws <see cref="ContractViolationException"/> with a message that names what was observed.
/// </summary>
/// <remarks>
/// <para>
/// The helper does not use the assertion library of a test framework, so the scenario sets stay free of any framework and can ship in a package that references none. The helper is public because a scenario set that lives outside this package asserts through it as well. It has no reflection:
/// values are described through <see cref="object.ToString"/>, text is escaped and shortened, so a failure message is readable and never carries a whole device output.
/// </para>
/// <para>
/// The asynchronous helpers bound every wait. A scenario that waits on the implementation under test through them fails with a message when the implementation hangs, instead of hanging the
/// test run, which is the failure mode that matters most for a transport.
/// </para>
/// </remarks>
public static class ContractCheck
{
	private const int EXCERPT_LENGTH = 80;

	/// <summary>Creates the exception that fails the scenario; the caller throws it, so the compiler sees the end of the path.</summary>
	/// <param name="message">What was observed.</param>
	/// <returns>The exception.</returns>
	public static ContractViolationException Fail(string message) => new(message);

	/// <summary>Creates the exception that ends the scenario as not applicable to the implementation at hand; the caller throws it.</summary>
	/// <param name="reason">Why the scenario does not apply.</param>
	/// <returns>The exception.</returns>
	public static ContractNotApplicableException NotApplicable(string reason) => new(reason);

	/// <summary>Ends the scenario as not applicable unless a condition holds.</summary>
	/// <param name="applicable">Whether the scenario can be exercised.</param>
	/// <param name="reason">Why the scenario does not apply when it cannot.</param>
	/// <exception cref="ContractNotApplicableException"><paramref name="applicable"/> is <see langword="false"/>.</exception>
	public static void Requires(bool applicable, string reason)
	{
		if (!applicable)
		{
			throw new ContractNotApplicableException(reason);
		}
	}

	/// <summary>Asserts that a condition holds.</summary>
	/// <param name="condition">The condition.</param>
	/// <param name="message">What was observed when it does not hold.</param>
	/// <exception cref="ContractViolationException">The condition is <see langword="false"/>.</exception>
	public static void True(bool condition, string message)
	{
		if (!condition)
		{
			throw new ContractViolationException(message);
		}
	}

	/// <summary>Asserts that a condition does not hold.</summary>
	/// <param name="condition">The condition.</param>
	/// <param name="message">What was observed when it holds.</param>
	/// <exception cref="ContractViolationException">The condition is <see langword="true"/>.</exception>
	public static void False(bool condition, string message)
	{
		if (condition)
		{
			throw new ContractViolationException(message);
		}
	}

	/// <summary>Asserts that two values are equal.</summary>
	/// <typeparam name="T">The type of the values.</typeparam>
	/// <param name="expected">The value the contract demands.</param>
	/// <param name="actual">The value that was observed.</param>
	/// <param name="subject">What was measured, in a few words.</param>
	/// <exception cref="ContractViolationException">The values differ.</exception>
	public static void Equal<T>(T expected, T actual, string subject)
	{
		if (!EqualityComparer<T>.Default.Equals(expected, actual))
		{
			throw new ContractViolationException($"{subject}: expected {Describe(expected)} but was {Describe(actual)}.");
		}
	}

	/// <summary>Asserts that two texts are equal and, when they are not, reports where they first differ.</summary>
	/// <param name="expected">The text the contract demands.</param>
	/// <param name="actual">The text that was observed.</param>
	/// <param name="subject">What was measured, in a few words.</param>
	/// <exception cref="ArgumentNullException"><paramref name="expected"/> or <paramref name="actual"/> is <see langword="null"/>.</exception>
	/// <exception cref="ContractViolationException">The texts differ.</exception>
	public static void EqualText(string expected, string actual, string subject)
	{
		ArgumentNullException.ThrowIfNull(expected);
		ArgumentNullException.ThrowIfNull(actual);

		if (string.Equals(expected, actual, StringComparison.Ordinal))
		{
			return;
		}

		int index = 0;
		int common = Math.Min(expected.Length, actual.Length);
		while (index < common && expected[index] == actual[index])
		{
			index++;
		}

		throw new ContractViolationException(
			$"{subject}: the texts differ at index {index} (expected length {expected.Length}, actual length {actual.Length}): expected {Describe(Excerpt(expected, index))} but was {Describe(Excerpt(actual, index))}.");
	}

	/// <summary>Asserts that two byte sequences are equal.</summary>
	/// <param name="expected">The bytes the contract demands.</param>
	/// <param name="actual">The bytes that were observed.</param>
	/// <param name="subject">What was measured, in a few words.</param>
	/// <exception cref="ContractViolationException">The sequences differ.</exception>
	public static void EqualBytes(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual, string subject)
	{
		if (expected.SequenceEqual(actual))
		{
			return;
		}

		int index = 0;
		int common = Math.Min(expected.Length, actual.Length);
		while (index < common && expected[index] == actual[index])
		{
			index++;
		}

		throw new ContractViolationException($"{subject}: the bytes differ at index {index} (expected length {expected.Length}, actual length {actual.Length}).");
	}

	/// <summary>Asserts that a value is not <see langword="null"/>.</summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="value">The value.</param>
	/// <param name="subject">What was measured, in a few words.</param>
	/// <returns>The value.</returns>
	/// <exception cref="ContractViolationException">The value is <see langword="null"/>.</exception>
	public static T NotNull<T>(T? value, string subject)
		where T : class => value ?? throw new ContractViolationException($"{subject}: expected a value but was null.");

	/// <summary>Asserts that a value is <see langword="null"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="subject">What was measured, in a few words.</param>
	/// <exception cref="ContractViolationException">The value is not <see langword="null"/>.</exception>
	public static void Null(object? value, string subject)
	{
		if (value is not null)
		{
			throw new ContractViolationException($"{subject}: expected null but was {Describe(value)}.");
		}
	}

	/// <summary>Asserts that a call took less than a bound.</summary>
	/// <param name="elapsed">How long it took.</param>
	/// <param name="bound">The longest time the contract allows.</param>
	/// <param name="subject">What was measured, in a few words.</param>
	/// <exception cref="ContractViolationException">The call took <paramref name="bound"/> or longer.</exception>
	public static void Within(TimeSpan elapsed, TimeSpan bound, string subject)
	{
		if (elapsed >= bound)
		{
			throw new ContractViolationException($"{subject}: took {elapsed.TotalMilliseconds:0} ms, the contract allows less than {bound.TotalMilliseconds:0} ms.");
		}
	}

	/// <summary>Waits for a task for at most a bound.</summary>
	/// <param name="task">The task.</param>
	/// <param name="bound">The longest time to wait.</param>
	/// <param name="subject">What is awaited, in a few words.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when <paramref name="task"/> has completed; an exception of <paramref name="task"/> propagates.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="task"/> is <see langword="null"/>.</exception>
	/// <exception cref="ContractViolationException"><paramref name="task"/> did not complete within <paramref name="bound"/>.</exception>
	public static async Task CompletesWithinAsync(Task task, TimeSpan bound, string subject, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(task);

		try
		{
			await task.WaitAsync(bound, cancellationToken).ConfigureAwait(false);
		}
		catch (TimeoutException ex) when (!task.IsCompleted)
		{
			throw new ContractViolationException($"{subject}: did not complete within {bound.TotalMilliseconds:0} ms.", ex);
		}
	}

	/// <summary>Waits for a task for at most a bound and returns its result.</summary>
	/// <typeparam name="T">The result type.</typeparam>
	/// <param name="task">The task.</param>
	/// <param name="bound">The longest time to wait.</param>
	/// <param name="subject">What is awaited, in a few words.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The result of <paramref name="task"/>; an exception of <paramref name="task"/> propagates.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="task"/> is <see langword="null"/>.</exception>
	/// <exception cref="ContractViolationException"><paramref name="task"/> did not complete within <paramref name="bound"/>.</exception>
	public static async Task<T> CompletesWithinAsync<T>(Task<T> task, TimeSpan bound, string subject, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(task);

		try
		{
			return await task.WaitAsync(bound, cancellationToken).ConfigureAwait(false);
		}
		catch (TimeoutException ex) when (!task.IsCompleted)
		{
			throw new ContractViolationException($"{subject}: did not complete within {bound.TotalMilliseconds:0} ms.", ex);
		}
	}

	/// <summary>Runs a synchronous call on a pool thread and asserts that it returns within a bound.</summary>
	/// <param name="action">The call.</param>
	/// <param name="bound">The longest time the call may take.</param>
	/// <param name="subject">What is called, in a few words.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the call has returned; an exception of the call propagates.</returns>
	/// <exception cref="ContractViolationException">The call did not return within <paramref name="bound"/>.</exception>
	public static Task ReturnsWithinAsync(Action action, TimeSpan bound, string subject, CancellationToken cancellationToken) =>
		CompletesWithinAsync(Task.Run(action, CancellationToken.None), bound, subject, cancellationToken);

	/// <summary>Asserts that an asynchronous call throws an exception of a type.</summary>
	/// <typeparam name="TException">The type, or a type derived from it.</typeparam>
	/// <param name="action">The call; it may throw synchronously or through its task.</param>
	/// <param name="subject">What is called, in a few words.</param>
	/// <returns>The exception.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
	/// <exception cref="ContractViolationException">The call returned normally or threw an exception of another type.</exception>
	public static async Task<TException> ThrowsAsync<TException>(Func<Task> action, string subject)
		where TException : Exception
	{
		ArgumentNullException.ThrowIfNull(action);

		try
		{
			await action().ConfigureAwait(false);
		}
		catch (TException expected)
		{
			return expected;
		}
		catch (Exception other)
		{
			throw new ContractViolationException($"{subject}: expected {typeof(TException).Name} but {other.GetType().Name} was thrown.", other);
		}

		throw new ContractViolationException($"{subject}: expected {typeof(TException).Name} but nothing was thrown.");
	}

	/// <summary>Asserts that an asynchronous call throws an exception of a type within a bound.</summary>
	/// <typeparam name="TException">The type, or a type derived from it.</typeparam>
	/// <param name="action">The call; it may throw synchronously or through its task.</param>
	/// <param name="bound">The longest time the call may take to throw.</param>
	/// <param name="subject">What is called, in a few words.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The exception.</returns>
	/// <exception cref="ContractViolationException">The call did not throw within <paramref name="bound"/>, returned normally or threw an exception of another type.</exception>
	public static Task<TException> ThrowsWithinAsync<TException>(Func<Task> action, TimeSpan bound, string subject, CancellationToken cancellationToken)
		where TException : Exception =>
		CompletesWithinAsync(ThrowsAsync<TException>(action, subject), bound, subject, cancellationToken);

	/// <summary>Asserts that an asynchronous call throws, whatever the type, and returns the exception.</summary>
	/// <param name="action">The call; it may throw synchronously or through its task.</param>
	/// <param name="subject">What is called, in a few words.</param>
	/// <returns>The exception.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
	/// <exception cref="ContractViolationException">The call returned normally.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The helper exists to capture whatever the implementation under test throws.")]
	public static async Task<Exception> ThrowsAnyAsync(Func<Task> action, string subject)
	{
		ArgumentNullException.ThrowIfNull(action);

		try
		{
			await action().ConfigureAwait(false);
		}
		catch (Exception thrown)
		{
			return thrown;
		}

		throw new ContractViolationException($"{subject}: expected an exception but nothing was thrown.");
	}

	/// <summary>Asserts that an asynchronous call throws, whatever the type, within a bound.</summary>
	/// <param name="action">The call; it may throw synchronously or through its task.</param>
	/// <param name="bound">The longest time the call may take to throw.</param>
	/// <param name="subject">What is called, in a few words.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The exception.</returns>
	/// <exception cref="ContractViolationException">The call did not throw within <paramref name="bound"/> or returned normally.</exception>
	public static Task<Exception> ThrowsAnyWithinAsync(Func<Task> action, TimeSpan bound, string subject, CancellationToken cancellationToken) =>
		CompletesWithinAsync(ThrowsAnyAsync(action, subject), bound, subject, cancellationToken);

	/// <summary>Asserts that a synchronous call throws an exception of a type.</summary>
	/// <typeparam name="TException">The type, or a type derived from it.</typeparam>
	/// <param name="action">The call.</param>
	/// <param name="subject">What is called, in a few words.</param>
	/// <returns>The exception.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
	/// <exception cref="ContractViolationException">The call returned normally or threw an exception of another type.</exception>
	public static TException Throws<TException>(Action action, string subject)
		where TException : Exception
	{
		ArgumentNullException.ThrowIfNull(action);

		try
		{
			action();
		}
		catch (TException expected)
		{
			return expected;
		}
		catch (Exception other)
		{
			throw new ContractViolationException($"{subject}: expected {typeof(TException).Name} but {other.GetType().Name} was thrown.", other);
		}

		throw new ContractViolationException($"{subject}: expected {typeof(TException).Name} but nothing was thrown.");
	}

	/// <summary>Asserts that an asynchronous call does not throw.</summary>
	/// <param name="action">The call.</param>
	/// <param name="subject">What is called, in a few words.</param>
	/// <returns>A task that completes when the call has returned.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
	/// <exception cref="ContractViolationException">The call threw.</exception>
	public static async Task DoesNotThrowAsync(Func<Task> action, string subject)
	{
		ArgumentNullException.ThrowIfNull(action);

		try
		{
			await action().ConfigureAwait(false);
		}
		catch (Exception thrown) when (thrown is not ContractViolationException and not ContractNotApplicableException)
		{
			throw new ContractViolationException($"{subject}: expected to complete but {thrown.GetType().Name} was thrown.", thrown);
		}
	}

	/// <summary>Describes a value for a message: text is escaped and shortened.</summary>
	/// <param name="value">The value.</param>
	/// <returns>A short description.</returns>
	public static string Describe(object? value) => value switch
	{
		null => "null",
		string text => $"\"{Escape(text.Length <= EXCERPT_LENGTH ? text : string.Concat(text.AsSpan(0, EXCERPT_LENGTH), "..."))}\"",
		IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
		_ => value.ToString() ?? value.GetType().Name,
	};

	private static string Excerpt(string text, int index)
	{
		int start = Math.Max(0, index - 10);
		int length = Math.Min(text.Length - start, EXCERPT_LENGTH);
		return text.Substring(start, length);
	}

	private static string Escape(string text)
	{
		StringBuilder builder = new(text.Length);
		foreach (char c in text)
		{
			_ = c switch
			{
				'\r' => builder.Append("\\r"),
				'\n' => builder.Append("\\n"),
				'\t' => builder.Append("\\t"),
				'\u001b' => builder.Append("\\e"),
				< ' ' => builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}"),
				_ => builder.Append(c),
			};
		}

		return builder.ToString();
	}
}
