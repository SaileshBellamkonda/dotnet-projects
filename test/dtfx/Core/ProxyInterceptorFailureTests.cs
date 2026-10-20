// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Tests of what the client proxies hand on when scheduling an activity fails at once, and of the type names they send for a generic activity.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProxyInterceptorFailureTests
{
	/// <summary>
	/// Verifies that a failure thrown while the activity is scheduled reaches the caller as it was thrown, not wrapped by the reflection call.
	/// </summary>
	[Fact]
	public void Client_SchedulingFailsAtOnce_ThrowsTheFailureItself()
	{
		// Arrange
		EOrchestrationContext context = FakeOrchestrationContext.Create(static _ => throw new InvalidDataException("cannot schedule"));
		IProxiedActivities client = context.CreateClient<IProxiedActivities>();

		// Act
		Exception? exception = Record.Exception(() => { _ = client.ReadAsync(); });

		// Assert
		Assert.IsType<InvalidDataException>(exception);
	}

	/// <summary>
	/// Verifies that the caller of a retryable client sees the failure of an activity with a result as it was thrown.
	/// </summary>
	[Fact]
	public async Task RetryableClient_SchedulingFailsAtOnce_ThrowsTheFailureItself()
	{
		// Arrange
		IProxiedActivities client = CreateRetryableClient();

		// Act and Assert
		await Assert.ThrowsAsync<InvalidDataException>(() => client.ReadAsync());
	}

	/// <summary>
	/// Verifies the same for an activity without a result.
	/// </summary>
	[Fact]
	public async Task RetryableClient_ActivityWithoutAResultFailsAtOnce_ThrowsTheFailureItself()
	{
		// Arrange
		IProxiedActivities client = CreateRetryableClient();

		// Act and Assert
		await Assert.ThrowsAsync<InvalidDataException>(() => client.WriteAsync());
	}

	/// <summary>
	/// Verifies that the type names of a generic activity do not depend on the current culture.
	/// </summary>
	/// <param name="culture">The current culture while the activity is scheduled.</param>
	[Theory]
	[InlineData("en-US")]
	[InlineData("tr-TR")]
	public void Client_GenericActivity_SendsTheSameTypeNamesUnderEveryCulture(string culture)
	{
		// Arrange
		object?[]? parameters = null;
		EOrchestrationContext context = FakeOrchestrationContext.Create(arguments =>
		{
			parameters = (object?[]?)arguments[^1];
			return null;
		});
		IProxiedActivities client = context.CreateClient<IProxiedActivities>();
		CultureInfo previous = CultureInfo.CurrentCulture;

		// Act
		try
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
			_ = client.EchoAsync(1);
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}

		// Assert
		Assert.NotNull(parameters);
		Assert.Equal(["System.Int32, System.Private.CoreLib"], Assert.IsType<string[]>(parameters[0]));
	}

	private static IProxiedActivities CreateRetryableClient()
	{
		EOrchestrationContext context = FakeOrchestrationContext.Create(static _ => throw new InvalidDataException("cannot schedule"));
		return context.CreateRetryableClient<IProxiedActivities>(new RetryOptions(TimeSpan.FromSeconds(1), 1));
	}
}
