// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// Provides an internal, reflection-based implementation of <see cref="MethodTaskActivity"/> for Durable Task Framework (DTFx) activities, enabling handling of generic, synchronous, and asynchronous activity methods.
/// </summary>
/// <remarks>
/// <para>
/// <b>Overview:</b> This class is a specialized internal extension of <see cref="MethodTaskActivity"/> designed to address serialization, generic method invocation, and result extraction challenges in Durable Task activities. It is intended for scenarios where activities may be defined as generic methods, return <see cref="Task"/> or <see cref="Task{TResult}"/>, or require injection of the orchestration context.
/// </para>
/// <para>
/// <b>Key Capabilities:</b>
/// <list type="bullet">
///   <item>Supports invocation of generic activity methods by resolving type arguments from serialized input, and binds their arguments against the closed method, so a parameter typed with a type argument (<c>TRequest record</c>) arrives as its real type.</item>
///   <item>Supports synchronous methods and methods returning <see cref="Task"/> or <see cref="Task{TResult}"/>. Any other awaitable (for example <see cref="ValueTask"/>) is rejected with a <see cref="NotSupportedException"/> at registration and at construction, because its result would not be awaited.</item>
///   <item>Injects <see cref="TaskContext"/> and <see cref="CancellationToken"/> into activity methods as needed for orchestration-aware logic.</item>
///   <item>Binds arguments so that a string that looks like a date keeps its exact text (see <see cref="VerbatimDateJsonDataConverter"/>).</item>
///   <item>Preserves original exception stack traces for accurate error reporting in orchestrations.</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration Notes:</b>
/// <list type="bullet">
///   <item>This class is a temporary workaround for limitations in the upstream Durable Task Extensions library. See <see href="https://github.com/lucaslorentz/durabletask-extensions/issues/45">lucaslorentz/durabletask-extensions#45</see> for context.</item>
///   <item>Argument binding is done by the upstream non-public <c>PrepareParameters</c> method, which is invoked by reflection. The upstream class keeps its own data converter in a private field, which this class replaces with a <see cref="VerbatimDateJsonDataConverter"/>. <see cref="EnsureCompatible"/> checks both dependencies once, at registration time, so an incompatible upstream version fails worker start-up and not a production run.</item>
///   <item>The upstream binder reads the method it was constructed with, so a generic activity method is closed over its type arguments first and a short-lived closed twin of this class binds the arguments. Nothing is stored on the instance: one instance can run any number of times, even concurrently, with different type arguments. <see cref="EnsureCompatible"/> also binds a generic probe, so an upstream change that breaks closed-method binding fails worker start-up too.</item>
///   <item>Intended for internal use by the DTFx infrastructure; not recommended for direct use in application code.</item>
/// </list>
/// </para>
/// <para>
/// <b>Date arguments:</b> A string, string array, or string dictionary argument keeps its text verbatim even when it looks like a date. A top-level <see cref="DateTime"/> or <see cref="Nullable{T}"/> of <see cref="DateTime"/> parameter is always handed over as <see cref="DateTimeKind.Utc"/>. A <see cref="DateTimeOffset"/> parameter keeps its offset. A date inside a nested object is parsed by the upstream rules for that member (see <see cref="VerbatimDateJsonDataConverter"/>).
/// </para>
/// <para>
/// <b>Security Considerations:</b> The type arguments of a generic activity are resolved from the serialized input by exact name, with no allowlist. They come from the orchestration that scheduled the activity, not from external input. Only trusted assemblies and types should be used with this mechanism.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Example: Invoking an activity method with orchestration context
/// var activity = new InternalMethodTaskActivity(instance, methodInfo);
/// string resultJson = await activity.RunAsync(context, inputJson);
/// </code>
/// </example>
/// <seealso cref="MethodTaskActivity"/>
/// <seealso cref="VerbatimDateJsonDataConverter"/>
/// <seealso href="https://github.com/lucaslorentz/durabletask-extensions">Durable Task Extensions</seealso>
internal sealed class InternalMethodTaskActivity : MethodTaskActivity
{
	/// <summary>
	/// The name of the private field of <see cref="MethodTaskActivity"/> that holds the converter used to read the argument array.
	/// </summary>
	internal const string BASE_CONVERTER_FIELD_NAME = "_dataConverter";

	/// <summary>
	/// The name of the non-public method of <see cref="MethodTaskActivity"/> that binds the serialized arguments to the method parameters.
	/// </summary>
	internal const string PREPARE_PARAMETERS_METHOD_NAME = "PrepareParameters";

	/// <summary>
	/// The upstream members this class depends on, resolved once.
	/// </summary>
	private static readonly Lazy<BaseBinding> _baseBinding = new(() => new BaseBinding(
		FindConverterField(typeof(MethodTaskActivity), BASE_CONVERTER_FIELD_NAME),
		FindPrepareParametersMethod(typeof(MethodTaskActivity), PREPARE_PARAMETERS_METHOD_NAME)));

	/// <summary>
	/// The one-time compatibility check, which caches a failure so every caller sees it.
	/// </summary>
	private static readonly Lazy<bool> _compatibility = new(RunCompatibilityCheck);

	/// <summary>
	/// The converter that replaces the argument converter of the upstream class. Shared by all activities, because the serializer behind it is thread-safe and holds no per-activity state.
	/// </summary>
	private static readonly VerbatimDateJsonDataConverter _argumentConverter = new();

	/// <summary>
	/// The data converter used to serialize the activity result. Shared by all activities for the same reason as <see cref="_argumentConverter"/>.
	/// </summary>
	private static readonly DataConverter _resultConverter = new TypelessJsonDataConverter();

	/// <summary>
	/// The method this activity runs. For a generic method this is the open definition, and a closed copy is made per run.
	/// </summary>
	private readonly MethodInfo _method;

	/// <summary>
	/// Creates the closed twin that binds the arguments of a generic method.
	/// </summary>
	private readonly Func<object?, MethodInfo, InternalMethodTaskActivity> _createTwin;

	/// <summary>
	/// The token handed to a <see cref="CancellationToken"/> parameter of the method.
	/// </summary>
	private readonly CancellationToken _stoppingToken;

	/// <summary>
	/// Initializes a new instance of the <see cref="InternalMethodTaskActivity"/> class and replaces the argument converter of the upstream class.
	/// </summary>
	/// <param name="instance">The object instance containing the activity method to invoke, or <see langword="null"/> for static methods.</param>
	/// <param name="methodInfo">The <see cref="MethodInfo"/> metadata describing the activity method to invoke, including support for generic and non-generic methods.</param>
	/// <param name="stoppingToken">The token handed to a <see cref="CancellationToken"/> parameter of the method; <see cref="CancellationToken.None"/> by default.</param>
	/// <exception cref="InvalidOperationException">Thrown when the upstream <see cref="MethodTaskActivity"/> no longer has the private members this class depends on.</exception>
	/// <exception cref="NotSupportedException">Thrown when the method returns an awaitable other than <see cref="Task"/> or <see cref="Task{TResult}"/>.</exception>
	internal InternalMethodTaskActivity(object? instance, MethodInfo methodInfo, CancellationToken stoppingToken = default)
		: this(instance, methodInfo, (twinInstance, closedMethod) => new InternalMethodTaskActivity(twinInstance, closedMethod, stoppingToken))
	{
		_stoppingToken = stoppingToken;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="InternalMethodTaskActivity"/> class with a custom factory for the closed twin, so a test can stand in for an upstream that does not bind closed methods.
	/// </summary>
	/// <param name="instance">The object instance containing the activity method to invoke, or <see langword="null"/> for static methods.</param>
	/// <param name="methodInfo">The <see cref="MethodInfo"/> metadata describing the activity method to invoke.</param>
	/// <param name="createTwin">Creates the activity over a method closed over its type arguments; it receives the instance and the closed method.</param>
	/// <exception cref="InvalidOperationException">Thrown when the upstream <see cref="MethodTaskActivity"/> no longer has the private members this class depends on.</exception>
	/// <exception cref="NotSupportedException">Thrown when the method returns an awaitable other than <see cref="Task"/> or <see cref="Task{TResult}"/>.</exception>
	internal InternalMethodTaskActivity(object? instance, MethodInfo methodInfo, Func<object?, MethodInfo, InternalMethodTaskActivity> createTwin)
		: base(instance, methodInfo)
	{
		ArgumentNullException.ThrowIfNull(createTwin);

		EnsureSupportedReturnType(methodInfo);
		_method = methodInfo;
		_createTwin = createTwin;
		_baseBinding.Value.ConverterField.SetValue(this, _argumentConverter);
	}

	/// <summary>
	/// Verifies that the activity method returns nothing, a plain value, a <see cref="Task"/> or a <see cref="Task{TResult}"/>.
	/// </summary>
	/// <param name="method">The activity method.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="method"/> is <see langword="null"/>.</exception>
	/// <exception cref="NotSupportedException">Thrown when the return type has an instance <c>GetAwaiter</c> method but is not a <see cref="Task"/>, for example <see cref="ValueTask"/> or <see cref="ValueTask{TResult}"/>.</exception>
	/// <remarks>
	/// <para>
	/// The runner awaits only <see cref="Task"/> results. Any other awaitable would be reported as complete before its work finished, its exceptions would go unobserved, and the awaitable struct itself would be serialized as the result; so the method is rejected up front instead. Called from the activity registration, so a worker fails to start, and again from the constructor.
	/// </para>
	/// </remarks>
	internal static void EnsureSupportedReturnType(MethodInfo method)
	{
		ArgumentNullException.ThrowIfNull(method);

		Type returnType = method.ReturnType;
		if (!typeof(Task).IsAssignableFrom(returnType)
			&& returnType.GetMethod("GetAwaiter", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes) is not null)
		{
			throw new NotSupportedException(
				$"Activity method '{method.DeclaringType?.Name}.{method.Name}' returns '{returnType.Name}', which is awaitable but is not a Task. Return Task or Task<T>, or a plain value for a synchronous method.");
		}
	}

	/// <summary>
	/// Gets the probe method that <see cref="EnsureCompatible"/> binds arguments for.
	/// </summary>
	/// <value>The <see cref="MethodInfo"/> of a method that takes a string and an untyped value.</value>
	internal static MethodInfo ProbeMethod { get; } = typeof(InternalMethodTaskActivity).GetMethod(nameof(Probe), BindingFlags.Static | BindingFlags.NonPublic)
		?? throw new InvalidOperationException($"The probe method '{nameof(Probe)}' is missing.");

	/// <summary>
	/// Gets the generic probe method that <see cref="EnsureCompatible"/> binds a closed-method argument for.
	/// </summary>
	/// <value>The <see cref="MethodInfo"/> of the open definition of a method that takes a value typed with its type argument.</value>
	internal static MethodInfo ProbeGenericMethod { get; } = typeof(InternalMethodTaskActivity).GetMethod(nameof(ProbeGeneric), BindingFlags.Static | BindingFlags.NonPublic)
		?? throw new InvalidOperationException($"The probe method '{nameof(ProbeGeneric)}' is missing.");

	/// <summary>
	/// Verifies, once per process, that the upstream binder still has the shape this class depends on, still binds date-shaped strings verbatim and still binds a parameter typed with a type argument of a closed method.
	/// </summary>
	/// <exception cref="InvalidOperationException">Thrown when the upstream private members are missing or have a different shape, or when the probe arguments are not bound verbatim.</exception>
	/// <remarks>
	/// <para>
	/// Called from the activity registration, so an incompatible upstream version breaks worker start-up with a clear message and not the first activity of a production run. A failure is cached, so every call fails the same way.
	/// </para>
	/// <para>
	/// A check that only looked for the field would miss the field becoming static or the binder changing how it converts tokens; so the check binds two date-shaped strings through a real activity and compares the result. A second check binds a value typed with a type argument of a generic method, which only works when the upstream binder reads the method it was constructed with.
	/// </para>
	/// </remarks>
	internal static void EnsureCompatible() => _ = _compatibility.Value;

	/// <summary>
	/// Finds the private instance field of the upstream class that holds the argument converter.
	/// </summary>
	/// <param name="baseType">The type to search, normally <see cref="MethodTaskActivity"/>.</param>
	/// <param name="fieldName">The name of the field.</param>
	/// <returns>The field, which is an instance field that can hold a <see cref="VerbatimDateJsonDataConverter"/>.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the field is missing, is static, or cannot hold the converter.</exception>
	internal static FieldInfo FindConverterField(Type baseType, string fieldName)
	{
		ArgumentNullException.ThrowIfNull(baseType);
		ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);

		FieldInfo? field = baseType.GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
		return field is not null && field.FieldType.IsAssignableFrom(typeof(VerbatimDateJsonDataConverter))
			? field
			: throw IncompatibleUpstream(baseType, $"the private instance field '{fieldName}' that can hold a {nameof(VerbatimDateJsonDataConverter)}");
	}

	/// <summary>
	/// Finds the non-public instance method of the upstream class that binds the serialized arguments.
	/// </summary>
	/// <param name="baseType">The type to search, normally <see cref="MethodTaskActivity"/>.</param>
	/// <param name="methodName">The name of the method.</param>
	/// <returns>The method, which takes the input text and a dictionary of injectable parameter factories.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the method is missing or has a different signature.</exception>
	internal static MethodInfo FindPrepareParametersMethod(Type baseType, string methodName)
	{
		ArgumentNullException.ThrowIfNull(baseType);
		ArgumentException.ThrowIfNullOrWhiteSpace(methodName);

		MethodInfo? method = baseType.GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
		ParameterInfo[]? parameters = method?.GetParameters();
		return method is not null
			&& typeof(object[]).IsAssignableFrom(method.ReturnType)
			&& parameters is [{ ParameterType: Type input }, { ParameterType: Type factories }]
			&& input == typeof(string)
			&& factories == typeof(Dictionary<Type, Func<object>>)
			? method
			: throw IncompatibleUpstream(baseType, $"the non-public instance method '{methodName}(string, Dictionary<Type, Func<object>>)' that returns object[]");
	}

	/// <summary>
	/// Checks that the activity binds the two date-shaped probe strings exactly as written.
	/// </summary>
	/// <param name="probe">An activity over <see cref="ProbeMethod"/>.</param>
	/// <exception cref="InvalidOperationException">Thrown when binding fails or changes a probe string.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure of the upstream binder means the dependency is incompatible, and is reported as such.")]
	internal static void VerifyVerbatimBinding(InternalMethodTaskActivity probe)
	{
		ArgumentNullException.ThrowIfNull(probe);

		const string First = "2026-01-01T10:00:00+05:30";
		const string Second = "2026-01-02T10:00:00Z";
		string input = $"[\"{First}\",\"{Second}\"]";

		object?[] parameters;
		try
		{
			parameters = probe.Bind(new TaskContext(new OrchestrationInstance()), input).Parameters;
		}
		catch (Exception ex)
		{
			throw IncompatibleUpstream(typeof(MethodTaskActivity), "a binder that accepts the probe arguments", ex);
		}

		if (parameters is not [string first, string second] || first != First || second != Second)
		{
			throw IncompatibleUpstream(typeof(MethodTaskActivity), "a binder that keeps date-shaped strings verbatim");
		}
	}

	/// <summary>
	/// Checks that the activity binds a parameter typed with a type argument to the closed type.
	/// </summary>
	/// <param name="probe">An activity over <see cref="ProbeGenericMethod"/>.</param>
	/// <exception cref="InvalidOperationException">Thrown when binding fails, or does not produce the closed method and the exact probe value.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure of the upstream binder means the dependency is incompatible, and is reported as such.")]
	internal static void VerifyGenericBinding(InternalMethodTaskActivity probe)
	{
		ArgumentNullException.ThrowIfNull(probe);

		const string Value = "2026-01-01T10:00:00+05:30";
		string typeName = string.Format(CultureInfo.InvariantCulture, "{0}, {1}", typeof(string).FullName, typeof(string).Assembly.GetName().Name);
		string input = $"[[\"{typeName}\"],[\"{Value}\"]]";

		(MethodInfo Method, object?[] Parameters) bound;
		try
		{
			bound = probe.Bind(new TaskContext(new OrchestrationInstance()), input);
		}
		catch (Exception ex)
		{
			throw IncompatibleUpstream(typeof(MethodTaskActivity), "a binder that accepts a parameter typed with a generic type argument", ex);
		}

		if (bound.Method.ContainsGenericParameters
			|| bound.Method.GetGenericArguments() is not [Type typeArgument]
			|| typeArgument != typeof(string)
			|| bound.Parameters is not [string value]
			|| value != Value)
		{
			throw IncompatibleUpstream(typeof(MethodTaskActivity), "a binder that binds a parameter typed with a generic type argument to the closed type, verbatim");
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// Executes the activity method with the provided input and context. Synchronous methods and methods returning <see cref="Task"/> or <see cref="Task{TResult}"/> are supported.
	/// </para>
	/// <para>
	/// <list type="bullet">
	///   <item>Resolves the type arguments of a generic method from the input.</item>
	///   <item>Prepares parameters using the base class's <c>PrepareParameters</c> method.</item>
	///   <item>Rethrows the exception of the activity method (or of the binder) itself and not the reflection wrapper, with its original stack trace.</item>
	/// </list>
	/// </para>
	/// </remarks>
	public override async Task<string> RunAsync(TaskContext context, string input)
	{
		(MethodInfo method, object?[] parameters) = Bind(context, input);

		// Invoke the actual activity method using reflection with the prepared parameters.
		// This allows the durable task framework to call any method annotated with [Activity]
		// without requiring specific interfaces or base classes.
		object? result = InvokeUnwrapped(method, Instance, parameters);

		// Await Task and Task<T> results, then serialize the value (null for a non-generic Task).
		object? value = await GetResultAsync(result, method.ReturnType).ConfigureAwait(false);
		return _resultConverter.Serialize(value);
	}

	/// <summary>
	/// Closes the method over its type arguments (if it is generic) and binds the serialized arguments to its parameters.
	/// </summary>
	/// <param name="context">The task context, injected into parameters of that type.</param>
	/// <param name="input">The serialized input: the argument array, or for a generic method <c>[[type names], [arguments]]</c>.</param>
	/// <returns>The method to invoke (closed over its type arguments if it is generic) and its arguments. Nothing is stored on the instance, so one instance can run any number of times, concurrently.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the input of a generic method is malformed or a type argument cannot be resolved.</exception>
	internal (MethodInfo Method, object?[] Parameters) Bind(TaskContext context, string input)
	{
		// Handle generic method resolution if the method contains generic parameters.
		if (_method.ContainsGenericParameters)
		{
			// The input is [[type names], [arguments]]. Read it without date parsing so the arguments keep their text.
			if (VerbatimDateJsonDataConverter.ReadArray(input) is not [JArray typeNames, JArray methodArguments])
			{
				throw new InvalidOperationException($"The input of the generic activity '{_method.Name}' must be a JSON array of two arrays: the type names and the arguments.");
			}

			// The upstream binder reads the method it was constructed with, so it must be constructed with the closed method:
			// a twin over the closed method binds the arguments, and nothing on this instance changes.
			MethodInfo closedMethod = _method.MakeGenericMethod(ResolveTypeArguments(typeNames));
			return _createTwin(Instance, closedMethod).Bind(context, methodArguments.ToString(Newtonsoft.Json.Formatting.None));
		}

		MethodInfo method = _method;
		string arguments = input;

		// The factories register TaskContext and CancellationToken as injectable dependencies, so activity
		// methods can ask for them by type. DTFx never cancels an activity, so the token is cancelled only when the
		// registration asked for the stopping token of the host.
		object[]? prepared = (object[]?)InvokeUnwrapped(_baseBinding.Value.PrepareParameters, this, [arguments, new Dictionary<Type, Func<object>>
		{
			[typeof(TaskContext)] = () => context,
			[typeof(CancellationToken)] = () => _stoppingToken
		}]);

		object?[] parameters = prepared is null ? [] : [.. prepared];
		NormalizeDateTimeParameters(method, parameters);
		return (method, parameters);
	}

	/// <summary>
	/// Resolves the type arguments of a generic activity from the type names in the input.
	/// </summary>
	/// <param name="typeNames">The array of assembly-qualified type names.</param>
	/// <returns>The resolved types, in order.</returns>
	/// <exception cref="InvalidOperationException">Thrown when a type name cannot be resolved.</exception>
	private static Type[] ResolveTypeArguments(JArray typeNames)
	{
		List<Type> types = [];
		foreach (JToken typeName in typeNames)
		{
			// Trusted: only the code of an orchestration writes the input of an activity (the activity proxy writes typeof names, in their exact case).
			string name = typeName.ToString();
			types.Add(Type.GetType(name, throwOnError: false, ignoreCase: false)
				?? throw new InvalidOperationException($"The generic type argument '{name}' could not be resolved from the input."));
		}

		return [.. types];
	}

	/// <summary>
	/// Hands every top-level <see cref="DateTime"/> or <see cref="Nullable{T}"/> of <see cref="DateTime"/> parameter over as <see cref="DateTimeKind.Utc"/>.
	/// </summary>
	/// <param name="method">The closed method whose parameters are inspected.</param>
	/// <param name="parameters">The bound arguments, updated in place.</param>
	/// <remarks>
	/// Because the argument text is no longer date-parsed on the way in, a date argument is converted by the standard parser, which yields <see cref="DateTimeKind.Local"/> for a value with an offset and <see cref="DateTimeKind.Unspecified"/> for one without. Activities have always received UTC, so the value is normalized here: a local time is converted to UTC and an unspecified time is taken to be UTC.
	/// </remarks>
	private static void NormalizeDateTimeParameters(MethodInfo method, object?[] parameters)
	{
		ParameterInfo[] declared = method.GetParameters();
		for (int i = 0; i < parameters.Length && i < declared.Length; i++)
		{
			Type type = declared[i].ParameterType;
			if (parameters[i] is DateTime value && (type == typeof(DateTime) || type == typeof(DateTime?)))
			{
				parameters[i] = value.Kind switch
				{
					DateTimeKind.Utc => value,
					DateTimeKind.Local => value.ToUniversalTime(),
					_ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
				};
			}
		}
	}

	/// <summary>
	/// Awaits the value the activity method returned and extracts its result.
	/// </summary>
	/// <param name="result">What the method returned: a <see cref="Task"/>, or a plain value for a synchronous method.</param>
	/// <param name="returnType">The declared (closed) return type of the method.</param>
	/// <returns>The plain value; the task result for a <see cref="Task{TResult}"/>; <see langword="null"/> for a non-generic <see cref="Task"/>.</returns>
	/// <remarks>
	/// The declared return type decides whether there is a result, not the runtime type: the task of an <see langword="async"/> method declared as <see cref="Task"/> derives from <c>Task&lt;VoidTaskResult&gt;</c>, and reading its result would return an internal void marker. An exception of a faulted task is rethrown as it is, with its original stack.
	/// </remarks>
	private static async Task<object?> GetResultAsync(object? result, Type returnType)
	{
		// A synchronous activity: the value is the result.
		if (result is not Task task)
		{
			return result;
		}

		await task.ConfigureAwait(false);

		return returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>)
			? returnType.GetProperty(nameof(Task<>.Result))!.GetValue(task)
			: null;
	}

	/// <summary>
	/// Invokes a method by reflection and rethrows the exception it threw and not the <see cref="TargetInvocationException"/> wrapper.
	/// </summary>
	/// <param name="method">The method to invoke.</param>
	/// <param name="target">The object to invoke it on, or <see langword="null"/> for a static method.</param>
	/// <param name="arguments">The arguments.</param>
	/// <returns>What the method returned.</returns>
	private static object? InvokeUnwrapped(MethodBase method, object? target, object?[]? arguments)
	{
		try
		{
			return method.Invoke(target, arguments);
		}
		catch (TargetInvocationException ex) when (ex.InnerException is not null)
		{
			// Preserve the original stack trace of the exception the invoked method threw.
			ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
			throw;
		}
	}

	/// <summary>
	/// Runs the compatibility check on a fresh probe activity.
	/// </summary>
	/// <returns><see langword="true"/> when the check passed (a failure throws).</returns>
	private static bool RunCompatibilityCheck()
	{
		VerifyVerbatimBinding(new InternalMethodTaskActivity(null, ProbeMethod));
		VerifyGenericBinding(new InternalMethodTaskActivity(null, ProbeGenericMethod));
		return true;
	}

	/// <summary>
	/// Creates the exception that reports an upstream shape this class cannot work with.
	/// </summary>
	/// <param name="upstreamType">The upstream type that was inspected.</param>
	/// <param name="expected">What was expected of it.</param>
	/// <param name="innerException">The failure that was observed, if any.</param>
	/// <returns>The exception to throw.</returns>
	private static InvalidOperationException IncompatibleUpstream(Type upstreamType, string expected, Exception? innerException = null)
		=> new(
			$"{nameof(InternalMethodTaskActivity)} is not compatible with the installed {upstreamType.FullName}: it needs {expected}. "
			+ "The LLL.DurableTask.Worker package was probably upgraded; review InternalMethodTaskActivity before using that version.",
			innerException);

	/// <summary>
	/// The probe the compatibility check binds arguments for.
	/// </summary>
	/// <param name="first">A string argument.</param>
	/// <param name="second">An untyped argument.</param>
	/// <returns>The arguments joined (the probe is never run, only bound).</returns>
	private static string Probe(string first, object second) => $"{first}|{second}";

	/// <summary>
	/// The generic probe the compatibility check binds a closed-method argument for.
	/// </summary>
	/// <typeparam name="T">The type argument.</typeparam>
	/// <param name="value">A value typed with the type argument.</param>
	/// <returns>The type name and the value joined (the probe is never run, only bound).</returns>
	private static string ProbeGeneric<T>(T value) => $"{typeof(T).Name}|{value}";

	/// <summary>
	/// The upstream members this class depends on.
	/// </summary>
	/// <param name="ConverterField">The private field that holds the argument converter.</param>
	/// <param name="PrepareParameters">The non-public method that binds the serialized arguments.</param>
	private readonly record struct BaseBinding(FieldInfo ConverterField, MethodInfo PrepareParameters);
}
