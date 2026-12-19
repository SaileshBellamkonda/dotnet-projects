// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Provides a simplified base class for Durable Task Framework orchestrations using <see langword="string"/> event and status types.
/// </summary>
/// <typeparam name="TInput">The input type for the orchestration, must inherit from <see cref="BaseInput"/>.</typeparam>
/// <typeparam name="TResult">The result type for the orchestration, must inherit from <see cref="BaseResult"/>.</typeparam>
/// <remarks>
/// <para>
/// This class is designed for orchestrations that do not require custom event or status types, reducing boilerplate code
/// and simplifying orchestration implementation. It inherits from the full generic version of <see cref="OrchestrationBase{TInput, TResult, TEvent, TStatus}"/>
/// with <see langword="string"/> specified for both event and status type parameters.
/// </para>
/// <para>
/// Use this base class when the orchestration workflow does not need strongly-typed external events or custom status reporting.
/// For scenarios requiring custom event or status types, use the full generic version <see cref="OrchestrationBase{TInput, TResult, TEvent, TStatus}"/>.
/// </para>
/// </remarks>
/// <seealso cref="OrchestrationBase{TInput, TResult, TEvent, TStatus}"/>
public abstract class OrchestrationBase<TInput, TResult> : OrchestrationBase<TInput, TResult, string, string>
	where TInput : BaseInput
	where TResult : BaseResult;

/// <summary>
/// Provides an abstract base class for Durable Task Framework orchestrations with strongly-typed input, result, event, and status types.
/// </summary>
/// <typeparam name="TInput">The input type for the orchestration, must inherit from <see cref="BaseInput"/>.</typeparam>
/// <typeparam name="TResult">The result type for the orchestration, must inherit from <see cref="BaseResult"/>.</typeparam>
/// <typeparam name="TEvent">The event type used for external events in the orchestration.</typeparam>
/// <typeparam name="TStatus">The status type used for orchestration status reporting.</typeparam>
/// <remarks>
/// <para>
/// This class provides the foundation for DTFx orchestrations with enhanced context management, typeless JSON serialization,
/// and support for custom event and status types. It automatically configures the DTFx runtime to use <see cref="TypelessJsonDataConverter"/>
/// for all serialization operations, ensuring consistent handling of data across orchestrations and activities. The converter writes no .NET type
/// information (no <c>$type</c>), so payloads are matched to types by property name only and polymorphic members are not round-tripped.
/// </para>
/// <para>
/// The class wraps the standard <see cref="OrchestrationContext"/> in an enhanced <see cref="EOrchestrationContext"/> that provides
/// additional functionality for activity scheduling with retry policies, dynamic proxy-based activity clients, and improved
/// orchestration management capabilities.
/// </para>
/// <para>
/// Derived classes must implement the <see cref="ExecuteAsync(EOrchestrationContext, TInput)"/> method to define the orchestration logic.
/// The enhanced context provides access to all DTFx features including activity scheduling, sub-orchestrations, timers, and external events.
/// </para>
/// </remarks>
/// <seealso cref="BaseInput"/>
/// <seealso cref="BaseResult"/>
/// <seealso cref="EOrchestrationContext"/>
/// <seealso cref="TaskOrchestration{TResult, TInput, TEvent, TStatus}"/>
public abstract class OrchestrationBase<TInput, TResult, TEvent, TStatus> : TaskOrchestration<TResult, TInput, TEvent, TStatus>
	where TInput : BaseInput
	where TResult : BaseResult
{
	/// <summary>
	/// Gets the data converter used for serializing orchestration input, output, and errors.
	/// </summary>
	/// <value>
	/// A <see cref="TypelessJsonDataConverter"/> instance configured for flexible, version-tolerant serialization.
	/// </value>
	/// <remarks>
	/// The typeless JSON converter writes no .NET type information (type name handling is off, so it never emits <c>$type</c>), which keeps
	/// payloads independent of CLR type and assembly names and lets orchestrations handle data across multiple application versions as long as
	/// the property names stay compatible. This is critical for long-running workflows. Because no type is carried, a polymorphic member is
	/// deserialized as its declared type only.
	/// </remarks>
	private readonly JsonDataConverter _dataConverter = new TypelessJsonDataConverter();

	/// <summary>
	/// Gets the enhanced orchestration context with additional functionality beyond the standard DTFx context.
	/// </summary>
	/// <value>
	/// An <see cref="EOrchestrationContext"/> instance that wraps the standard orchestration context, or <see langword="null"/> before execution starts.
	/// </value>
	/// <remarks>
	/// <para>
	/// This property is set during orchestration execution by the <see cref="RunTask(OrchestrationContext, TInput)"/> method.
	/// It provides advanced features including dynamic proxy-based activity clients with retry policies, improved error handling,
	/// and enhanced orchestration management capabilities.
	/// </para>
	/// <para>
	/// The context is accessible within the <see cref="ExecuteAsync(EOrchestrationContext, TInput)"/> method and should be used
	/// for all activity scheduling and orchestration operations.
	/// </para>
	/// </remarks>
	protected EOrchestrationContext? Context { get; private set; }

	// The events that arrived and no wait has taken yet, and the waits that no event has ended yet, both by event name.
	// A replay builds them again from the history, in the same order.
	private readonly Dictionary<string, Queue<string>> _receivedEvents = new(StringComparer.Ordinal);

	private readonly Dictionary<string, List<TaskCompletionSource<string>>> _eventWaits = new(StringComparer.Ordinal);

	/// <summary>
	/// Initializes a new instance of the <see cref="OrchestrationBase{TInput, TResult, TEvent, TStatus}"/> class.
	/// </summary>
	/// <remarks>
	/// The constructor configures the base class to use <see cref="TypelessJsonDataConverter"/> for all serialization
	/// operations. This ensures consistent data handling across orchestration inputs, outputs, and internal messages.
	/// </remarks>
	protected OrchestrationBase()
	{
		// Set the base class's data converter to the typeless JSON converter
		DataConverter = _dataConverter;
	}

	/// <summary>
	/// Executes the orchestration with the provided context and serialized input data.
	/// </summary>
	/// <param name="context">The orchestration context provided by the DTFx runtime.</param>
	/// <param name="input">The serialized orchestration input data in JSON format.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the serialized orchestration result as a JSON string.</returns>
	/// <remarks>
	/// This method is sealed to ensure consistent converter configuration across all orchestrations. It configures
	/// the context's message and error converters before delegating to the base implementation, which handles
	/// deserialization and invocation of <see cref="RunTask(OrchestrationContext, TInput)"/>.
	/// </remarks>
	public sealed override Task<string> Execute(OrchestrationContext context, string input)
	{
		// Configure converters for message and error serialization
		ConfigureConverters(context);
		// Delegate to base implementation for execution
		return base.Execute(context, input);
	}

	/// <summary>
	/// Runs the orchestration task with strongly-typed input and produces a strongly-typed result.
	/// </summary>
	/// <param name="context">The orchestration context provided by the DTFx runtime.</param>
	/// <param name="input">The strongly-typed input data deserialized from the orchestration start request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the strongly-typed orchestration result.</returns>
	/// <remarks>
	/// <para>
	/// This method is sealed to ensure consistent enhanced context creation. It wraps the standard <see cref="OrchestrationContext"/>
	/// in an <see cref="EOrchestrationContext"/> instance that provides additional capabilities including dynamic proxy-based
	/// activity clients and enhanced scheduling options.
	/// </para>
	/// <para>
	/// The enhanced context is exposed via the <see cref="Context"/> property and passed to the derived class implementation
	/// in the <see cref="ExecuteAsync(EOrchestrationContext, TInput)"/> method.
	/// </para>
	/// </remarks>
	public sealed override Task<TResult> RunTask(OrchestrationContext context, TInput input)
	{
		// Wrap the base context in an enhanced context for additional features
		Context = new EOrchestrationContext(context);
		// Delegate orchestration logic to derived class implementation
		return ExecuteAsync(Context, input);
	}

	/// <summary>
	/// Takes an external event of the instance: keeps it for <see cref="WaitForExternalEventAsync(string, TimeSpan)"/> and hands it to <c>OnEvent</c>.
	/// </summary>
	/// <param name="context">The orchestration context.</param>
	/// <param name="name">The name of the event.</param>
	/// <param name="input">The serialized payload.</param>
	/// <remarks>
	/// <para>
	/// When the event type is <see cref="string"/>, a payload that is a JSON object or array cannot be an event of that type: it is
	/// kept for a wait and not handed to <c>OnEvent</c>.
	/// </para>
	/// </remarks>
	public override void RaiseEvent(OrchestrationContext context, string name, string input)
	{
		Keep(name, input);

		if (typeof(TEvent) != typeof(string) || input is not ['{' or '[', ..])
		{
			base.RaiseEvent(context, name, input);
		}
	}

	/// <summary>
	/// Waits for an external event of this instance, for at most a given time.
	/// </summary>
	/// <param name="eventName">The name of the event, compared ordinally.</param>
	/// <param name="timeout">The longest time to wait, more than zero.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether the event arrived, and its serialized payload.</returns>
	/// <exception cref="ArgumentException"><paramref name="eventName"/> is <see langword="null"/> or blank.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is not more than zero.</exception>
	/// <exception cref="InvalidOperationException">The method is called outside <see cref="ExecuteAsync(EOrchestrationContext, TInput)"/>.</exception>
	/// <remarks>
	/// <para>
	/// An event that arrived before the call is returned at once, and each event ends one wait, in the order of arrival. Otherwise
	/// a durable timer runs against the event, and is cancelled when the event wins. The method is safe to replay. Await it in the
	/// orchestration body with <c>ConfigureAwait(true)</c>, as every await there.
	/// </para>
	/// </remarks>
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "An orchestration awaits only durable tasks, and Cancel completes synchronously: it only cancels the durable timer.")]
	protected async Task<ExternalEventWait> WaitForExternalEventAsync(string eventName, TimeSpan timeout)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
		EOrchestrationContext context = Context ?? throw new InvalidOperationException("An external event can only be awaited while the orchestration runs.");

		if (_receivedEvents.TryGetValue(eventName, out Queue<string>? received) && received.TryDequeue(out string? early))
		{
			return new ExternalEventWait(true, early);
		}

		// Default-constructed on purpose: the continuation runs on the orchestration's own context when the event is delivered.
		TaskCompletionSource<string> wait = new();
		if (!_eventWaits.TryGetValue(eventName, out List<TaskCompletionSource<string>>? waits))
		{
			_eventWaits.Add(eventName, waits = []);
		}

		waits.Add(wait);

		using CancellationTokenSource cancelTimer = new();
		Task<bool> timer = context.BaseContext.CreateTimer(context.CurrentUtcDateTime + timeout, true, cancelTimer.Token);
		_ = await Task.WhenAny(wait.Task, timer).ConfigureAwait(true);

		if (!wait.Task.IsCompleted)
		{
			// An event that arrives from now on is for the next wait.
			_ = waits.Remove(wait);
			return new ExternalEventWait(false, null);
		}

		// Cancel, not CancelAsync: an orchestration awaits only durable tasks.
		cancelTimer.Cancel();
		return new ExternalEventWait(true, await wait.Task.ConfigureAwait(true));
	}

	/// <summary>
	/// Waits for an external event of this instance, for at most a given time, and deserializes its payload.
	/// </summary>
	/// <typeparam name="T">The type of the payload.</typeparam>
	/// <param name="eventName">The name of the event, compared ordinally.</param>
	/// <param name="timeout">The longest time to wait, more than zero.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether the event arrived, and its payload read with the data converter of the orchestration.</returns>
	/// <exception cref="ArgumentException"><paramref name="eventName"/> is <see langword="null"/> or blank.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is not more than zero.</exception>
	/// <exception cref="InvalidOperationException">The method is called outside <see cref="ExecuteAsync(EOrchestrationContext, TInput)"/>.</exception>
	/// <remarks>
	/// <para>
	/// The wait is that of <see cref="WaitForExternalEventAsync(string, TimeSpan)"/>. A payload that cannot be read as
	/// <typeparamref name="T"/> throws the exception of the converter.
	/// </para>
	/// </remarks>
	protected async Task<ExternalEventWait<T>> WaitForExternalEventAsync<T>(string eventName, TimeSpan timeout)
	{
		ExternalEventWait wait = await WaitForExternalEventAsync(eventName, timeout).ConfigureAwait(true);

		return wait.Received
			? new ExternalEventWait<T>(true, _dataConverter.Deserialize<T>(wait.Payload))
			: new ExternalEventWait<T>(false, default);
	}

	// Gives an event to the oldest wait for its name, or keeps it for the next one.
	private void Keep(string name, string input)
	{
		if (_eventWaits.TryGetValue(name, out List<TaskCompletionSource<string>>? waits) && waits.Count > 0)
		{
			TaskCompletionSource<string> wait = waits[0];
			waits.RemoveAt(0);
			_ = wait.TrySetResult(input);
			return;
		}

		if (!_receivedEvents.TryGetValue(name, out Queue<string>? received))
		{
			_receivedEvents.Add(name, received = new());
		}

		received.Enqueue(input);
	}

	/// <summary>
	/// Configures JSON data converters for message and error serialization in the orchestration context.
	/// </summary>
	/// <param name="context">The orchestration context to configure.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// This method configures both the message data converter and error data converter to use <see cref="TypelessJsonDataConverter"/>.
	/// This ensures consistent serialization for activity inputs/outputs and exception details.
	/// </para>
	/// <para>
	/// Derived classes can override this method to provide custom converter configuration if needed, but should typically
	/// call the base implementation to maintain consistent serialization behavior.
	/// </para>
	/// </remarks>
	protected virtual void ConfigureConverters(OrchestrationContext context)
	{
		// Validate context argument
		ArgumentNullException.ThrowIfNull(context);
		// Set message and error converters to typeless JSON
		context.MessageDataConverter = _dataConverter;
		context.ErrorDataConverter = _dataConverter;
	}

	/// <summary>
	/// When overridden in a derived class, implements the orchestration logic using the enhanced context and input data.
	/// </summary>
	/// <param name="context">The enhanced orchestration context with advanced functionality for activity scheduling and orchestration management.</param>
	/// <param name="input">The strongly-typed input data deserialized from the orchestration start request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the strongly-typed orchestration result.</returns>
	/// <remarks>
	/// <para>
	/// This abstract method must be implemented by derived classes to define the orchestration workflow. The method receives
	/// an <see cref="EOrchestrationContext"/> that provides enhanced capabilities including dynamic proxy-based activity clients,
	/// retry policies, and improved orchestration management features.
	/// </para>
	/// <para>
	/// The orchestration logic should be deterministic and should not perform any non-deterministic operations such as
	/// generating random numbers, getting the current time (use <see cref="OrchestrationContext.CurrentUtcDateTime"/> instead),
	/// or making direct I/O calls. All external interactions must be performed through scheduled activities.
	/// </para>
	/// </remarks>
	protected abstract Task<TResult> ExecuteAsync(EOrchestrationContext context, TInput input);
}
