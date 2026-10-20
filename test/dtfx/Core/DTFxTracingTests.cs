// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Unit tests for <see cref="DTFxTracing"/>: the identifiers land on the ambient span and nowhere else.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DTFxTracingTests
{
	private const string SOURCE_NAME = "GoldBull.DTFx.Core.Tests.Tracing";

	/// <summary>
	/// Verifies that both identifiers are added to the current span as attributes.
	/// </summary>
	[Fact]
	public void TagCurrent_WithASpan_SetsBothIdentifiers()
	{
		// Arrange
		using ActivityListener listener = CreateListener();
		using ActivitySource source = new(SOURCE_NAME);
		using Activity? span = source.StartActivity("operation");

		// Act
		DTFxTracing.TagCurrent("instance-1", "execution-1");

		// Assert
		Assert.NotNull(span);
		Assert.Equal("instance-1", span.GetTagItem(DTFxTracing.INSTANCE_ID_ATTRIBUTE));
		Assert.Equal("execution-1", span.GetTagItem(DTFxTracing.EXECUTION_ID_ATTRIBUTE));
	}

	/// <summary>
	/// Verifies that a missing or empty identifier is left off instead of being written as an empty attribute.
	/// </summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public void TagCurrent_WithoutAnExecutionIdentifier_SetsOnlyTheInstance(string? executionId)
	{
		// Arrange
		using ActivityListener listener = CreateListener();
		using ActivitySource source = new(SOURCE_NAME);
		using Activity? span = source.StartActivity("operation");

		// Act
		DTFxTracing.TagCurrent("instance-1", executionId);

		// Assert
		Assert.NotNull(span);
		Assert.Equal("instance-1", span.GetTagItem(DTFxTracing.INSTANCE_ID_ATTRIBUTE));
		Assert.Null(span.GetTagItem(DTFxTracing.EXECUTION_ID_ATTRIBUTE));
	}

	/// <summary>
	/// Verifies that the call does nothing, and does not throw, when no span is current.
	/// </summary>
	[Fact]
	public void TagCurrent_WithoutASpan_DoesNothing()
	{
		// Arrange
		Activity.Current = null;

		// Act
		Exception? exception = Record.Exception(() => DTFxTracing.TagCurrent("instance-1", "execution-1"));

		// Assert
		Assert.Null(exception);
	}

	private static ActivityListener CreateListener()
	{
		ActivityListener listener = new()
		{
			ShouldListenTo = static source => source.Name == SOURCE_NAME,
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
		};
		ActivitySource.AddActivityListener(listener);
		return listener;
	}
}
