// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Pins the activity names and versions of <see cref="IJsonHttpActivities"/>: they are stored in the orchestration history, so renaming one strands every running orchestration that scheduled it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonHttpActivityContractTests
{
	/// <summary>
	/// Verifies the activity name and version of each method.
	/// </summary>
	/// <param name="methodName">The interface method.</param>
	/// <param name="activityName">The expected activity name.</param>
	[Theory]
	[InlineData(nameof(IJsonHttpActivities.GetV1Async), "JsonHttpGet")]
	[InlineData(nameof(IJsonHttpActivities.PostV1Async), "JsonHttpPost")]
	[InlineData(nameof(IJsonHttpActivities.PutV1Async), "JsonHttpPut")]
	[InlineData(nameof(IJsonHttpActivities.PatchV1Async), "JsonHttpPatch")]
	[InlineData(nameof(IJsonHttpActivities.DeleteV1Async), "JsonHttpDelete")]
	public void Method_HasTheStoredActivityNameAndVersion(string methodName, string activityName)
	{
		// Arrange
		MethodInfo method = typeof(IJsonHttpActivities).GetMethod(methodName)!;

		// Act
		ActivityAttribute? attribute = method.GetCustomAttribute<ActivityAttribute>();

		// Assert
		Assert.NotNull(attribute);
		Assert.Equal(activityName, attribute.Name);
		Assert.Equal("V1", attribute.Version);
	}

	/// <summary>
	/// Verifies that the interface declares exactly the five activities, so a sixth is a deliberate addition that gets its own pin.
	/// </summary>
	[Fact]
	public void Interface_DeclaresExactlyTheFiveActivityMethods()
	{
		// Act
		MethodInfo[] methods = typeof(IJsonHttpActivities).GetMethods();

		// Assert
		Assert.Equal(5, methods.Length);
		Assert.All(methods, static method =>
		{
			Assert.NotNull(method.GetCustomAttribute<ActivityAttribute>());
			Assert.Equal(typeof(Task<JsonHttpResponseV1>), method.ReturnType);
			Assert.Equal([typeof(JsonHttpRequestV1)], [.. method.GetParameters().Select(static p => p.ParameterType)]);
		});
	}
}
