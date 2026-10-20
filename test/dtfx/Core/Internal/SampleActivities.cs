// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// A nested data transfer object that holds every date-sensitive member shape, used to observe what the activity binder produces.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the JSON deserializer.")]
internal sealed record DatedPayload
{
	/// <summary>
	/// Gets the required date member.
	/// </summary>
	/// <value>The date.</value>
	public DateTime When { get; init; }

	/// <summary>
	/// Gets the optional date member.
	/// </summary>
	/// <value>The date, or <see langword="null"/>.</value>
	public DateTime? MaybeWhen { get; init; }

	/// <summary>
	/// Gets a text member.
	/// </summary>
	/// <value>The text.</value>
	public string? Text { get; init; }

	/// <summary>
	/// Gets a Newtonsoft object member.
	/// </summary>
	/// <value>The object.</value>
	public JObject? Rule { get; init; }

	/// <summary>
	/// Gets a string dictionary member.
	/// </summary>
	/// <value>The dictionary.</value>
	public Dictionary<string, string>? Fields { get; init; }
}

/// <summary>
/// A request record shaped like a ticket, bound to a parameter typed with a generic type argument.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the JSON deserializer.")]
internal sealed record TicketRecord
{
	/// <summary>
	/// Gets the ticket number.
	/// </summary>
	/// <value>The number.</value>
	public string? Number { get; init; }

	/// <summary>
	/// Gets the short description.
	/// </summary>
	/// <value>The description.</value>
	public string? ShortDescription { get; init; }

	/// <summary>
	/// Gets a date-shaped text member, which must not be rewritten.
	/// </summary>
	/// <value>The text.</value>
	public string? OpenedAt { get; init; }
}

/// <summary>
/// A response record shaped like <see cref="TicketRecord"/>, produced as the generic result type.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the JSON deserializer.")]
internal sealed record CreatedTicket
{
	/// <summary>
	/// Gets the ticket number.
	/// </summary>
	/// <value>The number.</value>
	public string? Number { get; init; }

	/// <summary>
	/// Gets the short description.
	/// </summary>
	/// <value>The description.</value>
	public string? ShortDescription { get; init; }

	/// <summary>
	/// Gets a date-shaped text member, which must not be rewritten.
	/// </summary>
	/// <value>The text.</value>
	public string? OpenedAt { get; init; }
}

/// <summary>
/// Activity methods that stand in for the methods the workers register: every return shape, parameter injection, generics, and one recorder per parameter shape.
/// </summary>
/// <remarks>
/// Instance methods on purpose: a registered activity is an instance method of a DI-resolved service. Recorders store what the binder produced in <see cref="Received"/>.
/// </remarks>
[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Activities are instance methods of a DI-resolved service, and the tests must exercise that shape.")]
[SuppressMessage("Design", "CA1024:Use properties where appropriate", Justification = "Activity methods are invoked by name, not read as properties.")]
[SuppressMessage("Major Code Smell", "S1144:Unused private types or members should be removed", Justification = "The fixture methods are invoked by reflection.")]
internal sealed class SampleActivities
{
	/// <summary>
	/// Gets the value the last recorder method received.
	/// </summary>
	/// <value>The received argument.</value>
	public object? Received { get; private set; }

	/// <summary>
	/// Returns the value (synchronous result).
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>The value.</returns>
	public string Echo(string value) => value;

	/// <summary>
	/// Returns <see langword="null"/> (synchronous null result).
	/// </summary>
	/// <returns><see langword="null"/>.</returns>
	public string? SyncNull() => null;

	/// <summary>
	/// Returns a value type synchronously.
	/// </summary>
	/// <returns>The number 42.</returns>
	public int SyncNumber() => 42;

	/// <summary>
	/// Returns a completed non-generic task.
	/// </summary>
	/// <returns>A completed task.</returns>
	public Task CompletedTask() => Task.CompletedTask;

	/// <summary>
	/// Is an <see langword="async"/> method returning a non-generic task (its runtime task derives from <c>Task&lt;VoidTaskResult&gt;</c>).
	/// </summary>
	/// <param name="value">The value, recorded.</param>
	/// <returns>A task.</returns>
	public async Task AsyncVoid(string value)
	{
		await Task.Yield();
		Received = value;
	}

	/// <summary>
	/// Returns the value after a real asynchronous hop.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>The value.</returns>
	public async Task<string> AsyncString(string value)
	{
		await Task.Yield();
		return value;
	}

	/// <summary>
	/// Returns a value type after a real asynchronous hop.
	/// </summary>
	/// <returns>The number 7.</returns>
	public async Task<int> AsyncNumber()
	{
		await Task.Yield();
		return 7;
	}

	/// <summary>
	/// Returns <see langword="null"/> after a real asynchronous hop.
	/// </summary>
	/// <returns><see langword="null"/>.</returns>
	public async Task<string?> AsyncNull()
	{
		await Task.Yield();
		return null;
	}

	/// <summary>
	/// Returns an already completed generic task.
	/// </summary>
	/// <returns>The text <c>done</c>.</returns>
	public Task<string> AlreadyCompleted() => Task.FromResult("done");

	/// <summary>
	/// Faults after a real asynchronous hop.
	/// </summary>
	/// <returns>Never returns.</returns>
	/// <exception cref="InvalidOperationException">Always.</exception>
	public async Task<string> FaultsAsynchronously()
	{
		await Task.Yield();
		throw new InvalidOperationException("async boom");
	}

	/// <summary>
	/// Throws synchronously.
	/// </summary>
	/// <returns>Never returns.</returns>
	/// <exception cref="ArgumentException">Always.</exception>
	public string ThrowsSynchronously() => throw new ArgumentException("sync boom");

	/// <summary>
	/// Throws synchronously from a method that is declared to return a task (it is not <see langword="async"/>).
	/// </summary>
	/// <returns>Never returns.</returns>
	/// <exception cref="NotSupportedException">Always.</exception>
	public Task<string> ThrowsBeforeReturningATask() => throw new NotSupportedException("task boom");

	/// <summary>
	/// Receives the injected task context.
	/// </summary>
	/// <param name="context">The injected context.</param>
	/// <param name="value">The value.</param>
	/// <returns>The orchestration instance id and the value.</returns>
	public string UsesContext(TaskContext context, string value) => $"{context.OrchestrationInstance.InstanceId}:{value}";

	/// <summary>
	/// Receives the injected cancellation token.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="cancellationToken">The injected token.</param>
	/// <returns>Whether the token can be cancelled, and the value.</returns>
	public string UsesToken(string value, CancellationToken cancellationToken) => $"{cancellationToken.CanBeCanceled}:{value}";

	/// <summary>
	/// Has an optional second parameter.
	/// </summary>
	/// <param name="first">The first value.</param>
	/// <param name="second">The second value.</param>
	/// <returns>Both values.</returns>
	public string Optional(string first, string second = "fallback") => $"{first}|{second}";

	/// <summary>
	/// A static activity.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>The value, upper-cased.</returns>
	public static string StaticEcho(string value) => value.ToUpperInvariant();

	/// <summary>
	/// Describes the closed type argument (a generic method whose type argument is not used by a parameter).
	/// </summary>
	/// <typeparam name="T">The type argument.</typeparam>
	/// <param name="id">The identifier.</param>
	/// <returns>The closed type name and the identifier.</returns>
	public Task<string> Describe<T>(string id) => Task.FromResult($"{typeof(T).Name}:{id}");

	/// <summary>
	/// Describes two closed type arguments.
	/// </summary>
	/// <typeparam name="TRequest">The first type argument.</typeparam>
	/// <typeparam name="TResponse">The second type argument.</typeparam>
	/// <param name="id">The identifier.</param>
	/// <returns>The closed type names and the identifier.</returns>
	public Task<string> DescribeTwo<TRequest, TResponse>(string id) => Task.FromResult($"{typeof(TRequest).Name}+{typeof(TResponse).Name}:{id}");

	/// <summary>
	/// Returns its argument unchanged from a generic method (shows what the generic input path does to the arguments).
	/// </summary>
	/// <typeparam name="T">The type argument, unused.</typeparam>
	/// <param name="value">The value.</param>
	/// <returns>The value.</returns>
	public Task<string> EchoWithTypeArgument<T>(string value) => Task.FromResult(value);

	/// <summary>
	/// Returns the default value of the type argument (a generic return type).
	/// </summary>
	/// <typeparam name="T">The type argument.</typeparam>
	/// <returns>The default value.</returns>
	public Task<T?> DefaultOf<T>() => Task.FromResult(default(T));

	/// <summary>
	/// Has a parameter typed with the type argument.
	/// </summary>
	/// <typeparam name="T">The type argument.</typeparam>
	/// <param name="record">The value, recorded.</param>
	/// <returns>The closed type name.</returns>
	public string TakesTypeArgument<T>(T record)
	{
		Received = record;
		return typeof(T).Name;
	}

	/// <summary>
	/// Has a parameter typed with the type argument and returns it with the closed type name, without recording anything on the instance (safe to run concurrently).
	/// </summary>
	/// <typeparam name="T">The type argument.</typeparam>
	/// <param name="value">The value.</param>
	/// <returns>The closed type name and the value.</returns>
	public Task<string> EchoTyped<T>(T value) => Task.FromResult($"{typeof(T).Name}:{value}");

	/// <summary>
	/// Shaped like the ServiceNow create activity: a request type argument for the record parameter, a response type argument for the result, optional trailing parameters and a cancellation token.
	/// </summary>
	/// <typeparam name="TReq">The request type.</typeparam>
	/// <typeparam name="TResp">The response type.</typeparam>
	/// <param name="tableName">The table name.</param>
	/// <param name="record">The record, recorded.</param>
	/// <param name="query">The optional query parameters.</param>
	/// <param name="apiVersion">The optional API version.</param>
	/// <param name="cancellationToken">The cancellation token, injected.</param>
	/// <returns>The record converted to the response type.</returns>
	public Task<TResp> CreateRecord<TReq, TResp>(
		string tableName,
		TReq record,
		Dictionary<string, string>? query = null,
		string? apiVersion = null,
		CancellationToken cancellationToken = default)
		where TReq : class
		where TResp : class
	{
		Received = record;
		return Task.FromResult(JToken.FromObject(record).ToObject<TResp>()!);
	}

	/// <summary>
	/// Records a string.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><c>ok</c>.</returns>
	public string TakeString(string value) => Record(value);

	/// <summary>
	/// Records a string array.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><c>ok</c>.</returns>
	public string TakeStringArray(string[] value) => Record(value);

	/// <summary>
	/// Records a string dictionary.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><c>ok</c>.</returns>
	public string TakeStringDictionary(Dictionary<string, string> value) => Record(value);

	/// <summary>
	/// Records an untyped value.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><c>ok</c>.</returns>
	public string TakeObject(object value) => Record(value);

	/// <summary>
	/// Records a dictionary of untyped values.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><c>ok</c>.</returns>
	public string TakeObjectDictionary(Dictionary<string, object> value) => Record(value);

	/// <summary>
	/// Records a Newtonsoft token.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><c>ok</c>.</returns>
	public string TakeToken(JToken value) => Record(value);

	/// <summary>
	/// Records a Newtonsoft object.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><c>ok</c>.</returns>
	public string TakeObjectToken(JObject value) => Record(value);

	/// <summary>
	/// Records a date.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><c>ok</c>.</returns>
	public string TakeDateTime(DateTime value) => Record(value);

	/// <summary>
	/// Records an optional date.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><c>ok</c>.</returns>
	public string TakeNullableDateTime(DateTime? value) => Record(value);

	/// <summary>
	/// Records a date with an offset.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><c>ok</c>.</returns>
	public string TakeDateTimeOffset(DateTimeOffset value) => Record(value);

	/// <summary>
	/// Records a nested data transfer object.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><c>ok</c>.</returns>
	public string TakePayload(DatedPayload value) => Record(value);

	/// <summary>
	/// Records a string and an untyped value (the shape the compatibility self-check uses).
	/// </summary>
	/// <param name="first">The string.</param>
	/// <param name="second">The untyped value.</param>
	/// <returns><c>ok</c>.</returns>
	public string TakeStringAndObject(string first, object second)
	{
		object?[] values = [first, second];
		Received = values;
		return "ok";
	}

	private string Record(object? value)
	{
		Received = value;
		return "ok";
	}
}
