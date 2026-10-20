// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// Tests of the return types that <see cref="InternalMethodTaskActivity"/> accepts: nothing, a plain value, <see cref="Task"/> and <see cref="Task{TResult}"/>, and not any other awaitable.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InternalMethodTaskActivityReturnTypeTests
{
	/// <summary>
	/// Verifies that an awaitable that is not a task is rejected, with a message that names the method and the type.
	/// </summary>
	/// <param name="methodName">The name of the fixture method.</param>
	[Theory]
	[InlineData(nameof(ReturnShapes.ReturnsValueTask))]
	[InlineData(nameof(ReturnShapes.ReturnsValueTaskOfString))]
	[InlineData(nameof(ReturnShapes.ReturnsCustomAwaitable))]
	public void EnsureSupportedReturnType_WithANonTaskAwaitable_ThrowsNotSupported(string methodName)
	{
		// Arrange
		MethodInfo method = typeof(ReturnShapes).GetMethod(methodName)!;

		// Act
		NotSupportedException exception = Assert.Throws<NotSupportedException>(() => InternalMethodTaskActivity.EnsureSupportedReturnType(method));

		// Assert
		Assert.Contains(methodName, exception.Message, StringComparison.Ordinal);
		Assert.Contains(method.ReturnType.Name, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a nothing, plain-value, <see cref="Task"/> or <see cref="Task{TResult}"/> return type is accepted.
	/// </summary>
	/// <param name="methodName">The name of the fixture method.</param>
	[Theory]
	[InlineData(nameof(ReturnShapes.ReturnsVoid))]
	[InlineData(nameof(ReturnShapes.ReturnsString))]
	[InlineData(nameof(ReturnShapes.ReturnsInt))]
	[InlineData(nameof(ReturnShapes.ReturnsTask))]
	[InlineData(nameof(ReturnShapes.ReturnsTaskOfString))]
	[InlineData(nameof(ReturnShapes.ReturnsGenericTask))]
	[InlineData(nameof(ReturnShapes.ReturnsGenericValue))]
	public void EnsureSupportedReturnType_WithASupportedReturnType_DoesNotThrow(string methodName)
	{
		// Arrange
		MethodInfo method = typeof(ReturnShapes).GetMethod(methodName)!;

		// Act
		Exception? exception = Record.Exception(() => InternalMethodTaskActivity.EnsureSupportedReturnType(method));

		// Assert
		Assert.Null(exception);
	}

	/// <summary>
	/// Verifies that the constructor rejects a method with an unsupported awaitable return type, so the check also holds without the registration path.
	/// </summary>
	[Fact]
	public void Constructor_WithAValueTaskMethod_ThrowsNotSupported()
	{
		// Arrange
		MethodInfo method = typeof(ReturnShapes).GetMethod(nameof(ReturnShapes.ReturnsValueTask))!;

		// Act
		NotSupportedException exception = Assert.Throws<NotSupportedException>(() => new InternalMethodTaskActivity(new ReturnShapes(), method));

		// Assert
		Assert.Contains(nameof(ReturnShapes.ReturnsValueTask), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> method is rejected with an <see cref="ArgumentNullException"/>.
	/// </summary>
	[Fact]
	public void EnsureSupportedReturnType_WithNullMethod_ThrowsArgumentNullException()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => InternalMethodTaskActivity.EnsureSupportedReturnType(null!));
	}

	/// <summary>
	/// Methods that return each shape, read by reflection.
	/// </summary>
	[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Activities are instance methods of a DI-resolved service, and the tests must exercise that shape.")]
	[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed", Justification = "The fixture methods are read by reflection.")]
	[SuppressMessage("Major Code Smell", "S1186:Methods should not be empty", Justification = "The fixture methods only need a return type.")]
	private sealed class ReturnShapes
	{
		/// <summary>Returns nothing.</summary>
		public void ReturnsVoid()
		{
		}

		/// <summary>Returns a string.</summary>
		/// <returns>The text.</returns>
		public string ReturnsString() => "value";

		/// <summary>Returns an integer.</summary>
		/// <returns>The number.</returns>
		public int ReturnsInt() => 1;

		/// <summary>Returns a task.</summary>
		/// <returns>A completed task.</returns>
		public Task ReturnsTask() => Task.CompletedTask;

		/// <summary>Returns a task of a string.</summary>
		/// <returns>A completed task.</returns>
		public Task<string> ReturnsTaskOfString() => Task.FromResult("value");

		/// <summary>Returns a task of the type argument.</summary>
		/// <typeparam name="T">The result type.</typeparam>
		/// <returns>A completed task.</returns>
		public Task<T?> ReturnsGenericTask<T>() => Task.FromResult<T?>(default);

		/// <summary>Returns the type argument.</summary>
		/// <typeparam name="T">The result type.</typeparam>
		/// <returns>The default value.</returns>
		public T? ReturnsGenericValue<T>() => default;

		/// <summary>Returns a value task.</summary>
		/// <returns>A completed value task.</returns>
		public ValueTask ReturnsValueTask() => ValueTask.CompletedTask;

		/// <summary>Returns a value task of a string.</summary>
		/// <returns>A completed value task.</returns>
		public ValueTask<string> ReturnsValueTaskOfString() => ValueTask.FromResult("value");

		/// <summary>Returns a custom awaitable.</summary>
		/// <returns>The awaitable.</returns>
		public CustomAwaitable ReturnsCustomAwaitable() => default;
	}

	/// <summary>
	/// A type that can be awaited because it has a <c>GetAwaiter</c> method, but is not a task.
	/// </summary>
	private readonly struct CustomAwaitable
	{
		/// <summary>
		/// Gets the awaiter.
		/// </summary>
		/// <returns>An awaiter of a completed task.</returns>
		public TaskAwaiter GetAwaiter() => Task.CompletedTask.GetAwaiter();
	}
}
