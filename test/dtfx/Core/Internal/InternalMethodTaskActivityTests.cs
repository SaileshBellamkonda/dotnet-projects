// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// Unit tests for <see cref="InternalMethodTaskActivity"/>: return shapes, exception surfacing, parameter injection, arity and the generic path.
/// </summary>
/// <remarks>
/// Written characterization-first: they pass against the implementation from before the simplification, and are the contract the refactor must keep.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InternalMethodTaskActivityTests
{
	/// <summary>
	/// Verifies that a synchronous result is serialized.
	/// </summary>
	[Fact]
	public async Task RunAsync_SynchronousMethod_SerializesTheResult()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.Echo), ActivityRunner.Input("hello"));

		// Assert
		Assert.Equal("\"hello\"", result);
	}

	/// <summary>
	/// Verifies that a synchronous value type result is serialized.
	/// </summary>
	[Fact]
	public async Task RunAsync_SynchronousValueType_SerializesTheNumber()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.SyncNumber), ActivityRunner.Input());

		// Assert
		Assert.Equal("42", result);
	}

	/// <summary>
	/// Verifies that a synchronous <see langword="null"/> result produces a null result (the converter serializes null as null, not as the text <c>null</c>).
	/// </summary>
	[Fact]
	public async Task RunAsync_SynchronousNull_SerializesNull()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.SyncNull), ActivityRunner.Input());

		// Assert
		Assert.Null(result);
	}

	/// <summary>
	/// Verifies that a completed non-generic task produces a null result.
	/// </summary>
	[Fact]
	public async Task RunAsync_CompletedNonGenericTask_SerializesNull()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.CompletedTask), ActivityRunner.Input());

		// Assert
		Assert.Null(result);
	}

	/// <summary>
	/// Verifies that an <see langword="async"/> method returning <see cref="Task"/> (whose runtime task derives from <c>Task&lt;VoidTaskResult&gt;</c>) is awaited, runs to completion, and produces a null result rather than a void-result object.
	/// </summary>
	[Fact]
	public async Task RunAsync_AsyncNonGenericTask_AwaitsAndSerializesNull()
	{
		// Act
		(SampleActivities fixture, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.AsyncVoid), ActivityRunner.Input("ran"));

		// Assert
		Assert.Null(result);
		Assert.Equal("ran", fixture.Received);
	}

	/// <summary>
	/// Verifies that the value of a generic task that finishes asynchronously is serialized.
	/// </summary>
	[Fact]
	public async Task RunAsync_AsyncGenericTask_SerializesTheValue()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.AsyncString), ActivityRunner.Input("hello"));

		// Assert
		Assert.Equal("\"hello\"", result);
	}

	/// <summary>
	/// Verifies that the value type result of a generic task is serialized.
	/// </summary>
	[Fact]
	public async Task RunAsync_AsyncGenericTaskOfValueType_SerializesTheNumber()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.AsyncNumber), ActivityRunner.Input());

		// Assert
		Assert.Equal("7", result);
	}

	/// <summary>
	/// Verifies that a generic task completing with <see langword="null"/> produces a null result (the converter serializes null as null, not as the text <c>null</c>).
	/// </summary>
	[Fact]
	public async Task RunAsync_AsyncGenericTaskOfNull_SerializesNull()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.AsyncNull), ActivityRunner.Input());

		// Assert
		Assert.Null(result);
	}

	/// <summary>
	/// Verifies that an already completed generic task is read without needing a continuation.
	/// </summary>
	[Fact]
	public async Task RunAsync_AlreadyCompletedGenericTask_SerializesTheValue()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.AlreadyCompleted), ActivityRunner.Input());

		// Assert
		Assert.Equal("\"done\"", result);
	}

	/// <summary>
	/// Verifies that a static activity method runs without an instance.
	/// </summary>
	[Fact]
	public async Task RunAsync_StaticMethod_RunsWithoutAnInstance()
	{
		// Arrange
		InternalMethodTaskActivity activity = ActivityRunner.Create(null, nameof(SampleActivities.StaticEcho));

		// Act
		string result = await ActivityRunner.RunAsync(activity, ActivityRunner.Input("abc"));

		// Assert
		Assert.Equal("\"ABC\"", result);
	}

	/// <summary>
	/// Verifies that a task that faults after an asynchronous hop surfaces the original exception type and message.
	/// </summary>
	[Fact]
	public async Task RunAsync_TaskThatFaultsAsynchronously_ThrowsTheOriginalException()
	{
		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => ActivityRunner.RunAsync(nameof(SampleActivities.FaultsAsynchronously), ActivityRunner.Input()));

		// Assert
		Assert.Equal("async boom", exception.Message);
	}

	/// <summary>
	/// Verifies that the stack of an asynchronous fault still names the activity method that threw.
	/// </summary>
	[Fact]
	public async Task RunAsync_TaskThatFaultsAsynchronously_KeepsTheOriginalStack()
	{
		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => ActivityRunner.RunAsync(nameof(SampleActivities.FaultsAsynchronously), ActivityRunner.Input()));

		// Assert
		Assert.Contains(nameof(SampleActivities.FaultsAsynchronously), exception.StackTrace, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an exception thrown synchronously is unwrapped from the reflection wrapper and keeps its stack.
	/// </summary>
	[Fact]
	public async Task RunAsync_MethodThatThrowsSynchronously_ThrowsTheUnwrappedException()
	{
		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => ActivityRunner.RunAsync(nameof(SampleActivities.ThrowsSynchronously), ActivityRunner.Input()));

		// Assert
		Assert.Equal("sync boom", exception.Message);
		Assert.Contains(nameof(SampleActivities.ThrowsSynchronously), exception.StackTrace, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a task-returning method that throws before it returns a task is unwrapped the same way.
	/// </summary>
	[Fact]
	public async Task RunAsync_TaskReturningMethodThatThrowsSynchronously_ThrowsTheUnwrappedException()
	{
		// Act
		NotSupportedException exception = await Assert.ThrowsAsync<NotSupportedException>(
			() => ActivityRunner.RunAsync(nameof(SampleActivities.ThrowsBeforeReturningATask), ActivityRunner.Input()));

		// Assert
		Assert.Equal("task boom", exception.Message);
	}

	/// <summary>
	/// Verifies that the <see cref="TaskContext"/> is injected and takes no slot in the serialized arguments.
	/// </summary>
	[Fact]
	public async Task RunAsync_TaskContextParameter_IsInjected()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.UsesContext), ActivityRunner.Input("value"));

		// Assert
		Assert.Equal("\"instance-1:value\"", result);
	}

	/// <summary>
	/// Verifies that a <see cref="CancellationToken"/> is injected (never cancellable: DTFx does not cancel an activity) and takes no slot in the serialized arguments.
	/// </summary>
	[Fact]
	public async Task RunAsync_CancellationTokenParameter_IsInjected()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.UsesToken), ActivityRunner.Input("value"));

		// Assert
		Assert.Equal("\"False:value\"", result);
	}

	/// <summary>
	/// Verifies that an omitted trailing optional parameter takes its default value.
	/// </summary>
	[Fact]
	public async Task RunAsync_OmittedOptionalParameter_UsesTheDefault()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.Optional), ActivityRunner.Input("one"));

		// Assert
		Assert.Equal("\"one|fallback\"", result);
	}

	/// <summary>
	/// Verifies that a supplied optional parameter overrides its default.
	/// </summary>
	[Fact]
	public async Task RunAsync_SuppliedOptionalParameter_OverridesTheDefault()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.Optional), ActivityRunner.Input("one", "two"));

		// Assert
		Assert.Equal("\"one|two\"", result);
	}

	/// <summary>
	/// Verifies that too few arguments are rejected with the upstream arity message, and not hidden behind the reflection wrapper.
	/// </summary>
	[Fact]
	public async Task RunAsync_TooFewArguments_ThrowsTheArityError()
	{
		// Act
		Exception exception = await Assert.ThrowsAsync<Exception>(
			() => ActivityRunner.RunAsync(nameof(SampleActivities.Echo), ActivityRunner.Input()));

		// Assert
		Assert.Equal("Activity expects at least 1 parameters but 0 were provided.", exception.Message);
	}

	/// <summary>
	/// Verifies that extra arguments are ignored and the leading ones are bound.
	/// </summary>
	[Fact]
	public async Task RunAsync_TooManyArguments_IgnoresTheExtraOnes()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(nameof(SampleActivities.Echo), ActivityRunner.Input("a", "b"));

		// Assert
		Assert.Equal("\"a\"", result);
	}

	/// <summary>
	/// Verifies that a generic activity with one type argument is closed over the type named in the input.
	/// </summary>
	[Fact]
	public async Task RunAsync_GenericMethodWithOneTypeArgument_ClosesOverTheNamedType()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(
			nameof(SampleActivities.Describe),
			ActivityRunner.GenericInput([typeof(int)], "id-1"));

		// Assert
		Assert.Equal("\"Int32:id-1\"", result);
	}

	/// <summary>
	/// Verifies that a generic activity with two type arguments is closed over both, in order.
	/// </summary>
	[Fact]
	public async Task RunAsync_GenericMethodWithTwoTypeArguments_ClosesOverBothTypes()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(
			nameof(SampleActivities.DescribeTwo),
			ActivityRunner.GenericInput([typeof(Guid), typeof(string)], "id-2"));

		// Assert
		Assert.Equal("\"Guid+String:id-2\"", result);
	}

	/// <summary>
	/// Verifies that the result of a generic activity is read through the closed return type.
	/// </summary>
	[Fact]
	public async Task RunAsync_GenericMethodWithGenericReturnType_SerializesTheClosedResult()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(
			nameof(SampleActivities.DefaultOf),
			ActivityRunner.GenericInput([typeof(int)]));

		// Assert
		Assert.Equal("0", result);
	}

	/// <summary>
	/// Verifies that an unresolvable type argument is rejected with an <see cref="InvalidOperationException"/>.
	/// </summary>
	[Fact]
	public async Task RunAsync_UnresolvableTypeArgument_ThrowsInvalidOperation()
	{
		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => ActivityRunner.RunAsync(
				nameof(SampleActivities.Describe),
				ActivityRunner.Raw("[\"No.Such.Type, NoSuchAssembly\"]", "[\"id-1\"]")));

		// Assert
		Assert.Contains("'No.Such.Type, NoSuchAssembly'", exception.Message, StringComparison.Ordinal);
		Assert.Contains("could not be resolved", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that type names are matched with their exact case, so a payload cannot select a type by a case-folded name.
	/// </summary>
	[Fact]
	public async Task RunAsync_TypeArgumentWithTheWrongCase_ThrowsInvalidOperation()
	{
		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => ActivityRunner.RunAsync(
				nameof(SampleActivities.Describe),
				ActivityRunner.Raw("[\"system.int32, System.Private.CoreLib\"]", "[\"id-1\"]")));

		// Assert
		Assert.Contains("'system.int32, System.Private.CoreLib'", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the input of a generic activity must be the pair of type names and arguments.
	/// </summary>
	/// <param name="input">The malformed input.</param>
	[Theory]
	[InlineData("[]")]
	[InlineData("[[\"System.Int32, System.Private.CoreLib\"]]")]
	[InlineData("[\"System.Int32, System.Private.CoreLib\", \"id-1\"]")]
	public async Task RunAsync_GenericMethodWithMalformedInput_ThrowsInvalidOperation(string input)
	{
		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => ActivityRunner.RunAsync(nameof(SampleActivities.Describe), input));

		// Assert
		Assert.Contains(nameof(SampleActivities.Describe), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that one activity instance can run again with other type arguments: nothing from a run is kept on the instance.
	/// </summary>
	[Fact]
	public async Task RunAsync_SameInstanceWithOtherTypeArguments_UsesTheNewTypeArguments()
	{
		// Arrange
		InternalMethodTaskActivity activity = ActivityRunner.Create(new SampleActivities(), nameof(SampleActivities.Describe));

		// Act
		string first = await ActivityRunner.RunAsync(activity, ActivityRunner.GenericInput([typeof(int)], "id-1"));
		string second = await ActivityRunner.RunAsync(activity, ActivityRunner.GenericInput([typeof(string)], "id-2"));
		string third = await ActivityRunner.RunAsync(activity, ActivityRunner.GenericInput([typeof(Guid)], "id-3"));

		// Assert
		Assert.Equal("\"Int32:id-1\"", first);
		Assert.Equal("\"String:id-2\"", second);
		Assert.Equal("\"Guid:id-3\"", third);
	}

	/// <summary>
	/// Verifies that sixteen generic activities running at the same time do not see each other's type arguments or arguments.
	/// </summary>
	[Fact]
	public async Task RunAsync_ManyActivitiesInParallel_DoNotCrossTalk()
	{
		// Arrange
		Type[] types = [typeof(int), typeof(string), typeof(Guid), typeof(DateTime)];
		SampleActivities fixture = new();

		// Act
		string[] results = await Task.WhenAll(Enumerable.Range(0, 16).Select(async i =>
		{
			await Task.Yield();
			return await ActivityRunner.RunAsync(
				ActivityRunner.Create(fixture, nameof(SampleActivities.Describe)),
				ActivityRunner.GenericInput([types[i % types.Length]], $"id-{i}"));
		}));

		// Assert
		for (int i = 0; i < results.Length; i++)
		{
			Assert.Equal($"\"{types[i % types.Length].Name}:id-{i}\"", results[i]);
		}
	}
}
