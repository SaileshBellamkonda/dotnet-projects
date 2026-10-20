// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Tests of the argument checks of <see cref="DTFxCoreOrchestrationContextExtensions"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OrchestrationContextClientTests
{
	/// <summary>
	/// Verifies that a client of a class is refused with a message that names the class.
	/// </summary>
	[Fact]
	public void CreateClient_ForAClass_NamesTheTypeInTheError()
	{
		// Arrange
		EOrchestrationContext context = FakeOrchestrationContext.Create();

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => context.CreateClient<Uri>());

		// Assert
		Assert.Contains(nameof(Uri), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a retryable client of a class is refused with a message that names the class.
	/// </summary>
	[Fact]
	public void CreateRetryableClient_ForAClass_NamesTheTypeInTheError()
	{
		// Arrange
		EOrchestrationContext context = FakeOrchestrationContext.Create();
		RetryOptions retryOptions = new(TimeSpan.FromSeconds(1), 1);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => context.CreateRetryableClient<Uri>(retryOptions));

		// Assert
		Assert.Contains(nameof(Uri), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a retryable client without retry options is refused when it is created, not when an activity is scheduled.
	/// </summary>
	[Fact]
	public void CreateRetryableClient_WithoutRetryOptions_ThrowsArgumentNullException()
	{
		// Arrange
		EOrchestrationContext context = FakeOrchestrationContext.Create();

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => context.CreateRetryableClient<IProxiedActivities>(null!));

		// Assert
		Assert.Equal("retryOptions", exception.ParamName);
	}
}
