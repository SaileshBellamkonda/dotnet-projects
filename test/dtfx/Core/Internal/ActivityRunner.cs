// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// Builds activities over <see cref="SampleActivities"/> and runs them the way the Durable Task worker does: a JSON array of arguments in, a JSON result out.
/// </summary>
internal static class ActivityRunner
{
	private static readonly TypelessJsonDataConverter _writer = new();

	/// <summary>
	/// Creates the activity for a method of <see cref="SampleActivities"/>.
	/// </summary>
	/// <param name="instance">The instance the method runs on, or <see langword="null"/> for a static method.</param>
	/// <param name="methodName">The method name.</param>
	/// <returns>The activity.</returns>
	public static InternalMethodTaskActivity Create(SampleActivities? instance, string methodName)
	{
		MethodInfo method = typeof(SampleActivities).GetMethod(methodName)
			?? throw new InvalidOperationException($"The fixture has no method named '{methodName}'.");
		return new InternalMethodTaskActivity(instance, method);
	}

	/// <summary>
	/// Runs the activity with the given raw JSON input.
	/// </summary>
	/// <param name="activity">The activity.</param>
	/// <param name="input">The raw JSON input (a JSON array of the arguments).</param>
	/// <returns>The JSON result.</returns>
	public static Task<string> RunAsync(InternalMethodTaskActivity activity, string input)
		=> activity.RunAsync(NewContext(), input);

	/// <summary>
	/// Runs a method of a fresh <see cref="SampleActivities"/> with the given raw JSON input.
	/// </summary>
	/// <param name="methodName">The method name.</param>
	/// <param name="input">The raw JSON input.</param>
	/// <returns>The fixture (to read what it received) and the JSON result.</returns>
	public static async Task<(SampleActivities Fixture, string Result)> RunAsync(string methodName, string input)
	{
		SampleActivities fixture = new();
		string result = await RunAsync(Create(fixture, methodName), input).ConfigureAwait(false);
		return (fixture, result);
	}

	/// <summary>
	/// Creates the task context the worker passes to an activity.
	/// </summary>
	/// <returns>A context for the orchestration instance <c>instance-1</c>.</returns>
	public static TaskContext NewContext()
		=> new(new OrchestrationInstance { InstanceId = "instance-1", ExecutionId = "execution-1" });

	/// <summary>
	/// Serializes arguments the way the orchestration side does when it schedules an activity.
	/// </summary>
	/// <param name="arguments">The arguments.</param>
	/// <returns>The JSON array.</returns>
	public static string Input(params ReadOnlySpan<object?> arguments)
	{
		// A span cannot be boxed, so copy it: the converter must see the same object[] the orchestration side serializes.
		object?[] values = [.. arguments];
		return _writer.Serialize(values);
	}

	/// <summary>
	/// Builds the input of a generic activity the way the activity proxy does: <c>[[type names], [arguments]]</c>.
	/// </summary>
	/// <param name="typeArguments">The type arguments.</param>
	/// <param name="arguments">The arguments.</param>
	/// <returns>The JSON array.</returns>
	public static string GenericInput(Type[] typeArguments, params ReadOnlySpan<object?> arguments)
	{
		string[] names = [.. typeArguments.Select(x => string.Format(CultureInfo.CurrentCulture, "{0}, {1}", x.FullName, x.Assembly.FullName?.Split(',').First()))];
		object?[] values = [.. arguments];
		object?[] payload = [names, values];
		return _writer.Serialize(payload);
	}

	/// <summary>
	/// Joins raw JSON values into a JSON array, so a test controls the exact text of every argument.
	/// </summary>
	/// <param name="rawJson">The raw JSON values.</param>
	/// <returns>The JSON array.</returns>
	public static string Raw(params IEnumerable<string> rawJson)
		=> "[" + string.Join(',', rawJson) + "]";
}
