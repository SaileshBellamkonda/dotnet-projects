// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Behavior coverage for <see cref="MethodStep"/> — the engine's reflected-method step.
/// </summary>
/// <remarks>
/// The wire shape is the load-bearing part, not the reflection: <see cref="MethodStep"/> is one half of a pair
/// whose other half is the step client proxy that produces the input it parses. The two never see each
/// other's code, only the format between them, and that format is pinned by the <c>GenericInvocationArray</c>
/// golden — so the generic case below is written against the golden's exact bytes rather than against a shape
/// invented here to match the implementation.
/// </remarks>
public sealed class MethodStepTests
{
	private static readonly StepRunContext _context = new() { Instance = new WorkflowInstanceId { InstanceId = "instance-1", ExecutionId = "exec-1" } };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ArgumentsAreReadPositionallyFromTheInputArray()
	{
		MethodStep step = NewStep(nameof(Target.ConcatAsync));

		string? result = await step.Run(_context, """["a",2]""");

		Assert.Equal("\"a:2\"", result);
	}

	/// <summary>
	/// A <see cref="StepRunContext"/> parameter is supplied by the engine, never taken from the input array.
	/// </summary>
	/// <remarks>
	/// The proxy that produces the input has no context to send, so a context parameter that consumed an array
	/// slot would silently shift every following argument by one.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AContextParameter_IsInjectedRatherThanConsumingAnArgument()
	{
		MethodStep step = NewStep(nameof(Target.WithContextAsync));

		string? result = await step.Run(_context, """["payload"]""");

		Assert.Equal("\"instance-1:payload\"", result);
	}

	/// <summary>A cancellation-token parameter is likewise injected; the proxy strips tokens before scheduling.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACancellationTokenParameter_IsInjectedRatherThanConsumingAnArgument()
	{
		MethodStep step = NewStep(nameof(Target.WithTokenAsync));

		string? result = await step.Run(_context, """["payload"]""");

		Assert.Equal("\"payload:False\"", result);
	}

	/// <summary>
	/// The injected token is the run context's own — the dispatcher's abort/lease-loss token when run through the
	/// pump — not a hardcoded <see cref="CancellationToken.None"/> that could never observe either.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACancellationTokenParameter_ReceivesTheRunContextsTokenRatherThanAHardcodedNone()
	{
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();
		StepRunContext canceledContext = new() { Instance = _context.Instance, CancellationToken = cancellation.Token };
		MethodStep step = NewStep(nameof(Target.WithTokenAsync));

		string? result = await step.Run(canceledContext, """["payload"]""");

		Assert.Equal("\"payload:True\"", result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnOptionalParameter_FallsBackToItsDefaultWhenTheArrayRunsOut()
	{
		MethodStep step = NewStep(nameof(Target.WithOptionalAsync));

		Assert.Equal("\"a:fallback\"", await step.Run(_context, """["a"]"""));
		Assert.Equal("\"a:given\"", await step.Run(_context, """["a","given"]"""));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TooFewArguments_IsReportedRatherThanInvokedWithGarbage()
	{
		MethodStep step = NewStep(nameof(Target.ConcatAsync));

		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => step.Run(_context, """["a"]"""));

		Assert.Contains(nameof(Target.ConcatAsync), thrown.Message, StringComparison.Ordinal);
	}

	/// <summary>A step invoked with no input at all reads as no arguments, not as a malformed array.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ANullInput_IsTreatedAsAnEmptyArgumentList()
	{
		MethodStep step = NewStep(nameof(Target.NoArgumentsAsync));

		Assert.Equal("\"nothing to do\"", await step.Run(_context, null));
	}

	/// <summary>
	/// The generic path, driven by the checked-in <c>GenericInvocationArray</c> golden verbatim.
	/// </summary>
	/// <remarks>
	/// Both halves of the golden are exercised: the type-name array closes the open generic method, and the
	/// second element becomes the flat argument list — including its embedded raw-JSON payload, which must
	/// arrive as a deserialized object rather than as a string containing JSON.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AGenericMethod_IsClosedFromTheGoldensTypeNamesAndInvokedWithItsArguments()
	{
		MethodStep step = NewStep(nameof(Target.GenericAsync));
		string golden = await File.ReadAllTextAsync(
			Path.Combine(Serializing.WireFormatGoldenTests._goldensDirectory, "GenericInvocationArray.json"),
			TestContext.Current.CancellationToken);

		string? result = await step.Run(_context, golden);

		Assert.Equal("\"System.String|plain-arg|raw-json-payload\"", result);
	}

	/// <summary>
	/// The generic path for a method returning a bare <see cref="Task"/>, driven by the same golden: the shape
	/// does not depend on whether the method has a result, and the step proxy must schedule it that way for both.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AGenericBareTaskMethod_IsClosedFromTheGoldensTypeNamesAndInvokedWithItsArguments()
	{
		Target target = new();
		MethodStep step = new(target, typeof(Target).GetMethod(nameof(Target.GenericNoResultAsync))!);
		string golden = await File.ReadAllTextAsync(
			Path.Combine(Serializing.WireFormatGoldenTests._goldensDirectory, "GenericInvocationArray.json"),
			TestContext.Current.CancellationToken);

		string? result = await step.Run(_context, golden);

		Assert.Null(result);
		Assert.Equal("System.String|plain-arg|raw-json-payload", Assert.Single(target.GenericNoResultCalls));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUnresolvableGenericTypeName_IsReportedRatherThanSilentlyIgnored()
	{
		MethodStep step = NewStep(nameof(Target.GenericAsync));

		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(
			() => step.Run(_context, """[["Not.A.Real.Type, Nowhere"],["a",{}]]"""));

		Assert.Contains("Not.A.Real.Type", thrown.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ABareTaskReturn_SerializesAsNoResult()
	{
		MethodStep step = NewStep(nameof(Target.NoResultAsync));

		Assert.Null(await step.Run(_context, """["a"]"""));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASynchronousReturn_IsSerializedWithoutAwaiting()
	{
		MethodStep step = NewStep(nameof(Target.Synchronous));

		Assert.Equal("\"sync\"", await step.Run(_context, "[]"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStaticMethod_IsInvokedWithoutAnInstance()
	{
		MethodStep step = new(instance: null, typeof(Target).GetMethod(nameof(Target.StaticAsync))!);

		Assert.Equal("\"static:a\"", await step.Run(_context, """["a"]"""));
	}

	/// <summary>
	/// A step's own exception must reach the engine as itself, not wrapped by the reflection that invoked it.
	/// </summary>
	/// <remarks>
	/// <see cref="MethodBase.Invoke(object, object[])"/> wraps everything the target throws in a
	/// <see cref="TargetInvocationException"/>. Letting that through would hand the workflow a failure whose
	/// type and message describe the invocation machinery rather than what actually went wrong — and a
	/// retry policy keyed on the real exception type would never match.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AThrowingMethod_SurfacesItsOwnExceptionUnwrapped()
	{
		MethodStep step = NewStep(nameof(Target.ThrowsAsync));

		InvalidTimeZoneException thrown = await Assert.ThrowsAsync<InvalidTimeZoneException>(() => step.Run(_context, "[]"));

		Assert.Equal("from inside the step", thrown.Message);
	}

	/// <summary>
	/// A method that throws only after an internal await — so its task is still running when the awaiter is
	/// first inspected — surfaces its exception the same way.
	/// </summary>
	/// <remarks>
	/// This is the continuation branch of the reflective await, and the only test that reaches it: every other
	/// failing case here returns an already-faulted task, which completes synchronously and never registers a
	/// continuation. Carried over from the tests for the hosting-layer implementation this replaces.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AMethodThrowingAfterAnInternalAwait_SurfacesItsOwnExceptionToo()
	{
		MethodStep step = NewStep(nameof(Target.ThrowsAfterAwaitAsync));

		InvalidTimeZoneException thrown = await Assert.ThrowsAsync<InvalidTimeZoneException>(() => step.Run(_context, "[]"));

		Assert.Equal("thrown after yielding", thrown.Message);
	}

	/// <summary>A method that throws before returning a task fails the same way as one that faults its task.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AMethodThrowingSynchronously_SurfacesItsOwnExceptionToo()
	{
		MethodStep step = NewStep(nameof(Target.ThrowsSynchronously));

		InvalidTimeZoneException thrown = await Assert.ThrowsAsync<InvalidTimeZoneException>(() => step.Run(_context, "[]"));

		Assert.Equal("thrown before any task existed", thrown.Message);
	}

	private static MethodStep NewStep(string methodName) => new(new Target(), typeof(Target).GetMethod(methodName)!);
}

/// <summary>The reflected target <see cref="MethodStepTests"/> invokes through <see cref="MethodStep"/>.</summary>
/// <remarks>Its members are deliberately instance members where they could be static: resolving an instance to invoke against is part of what is under test.</remarks>
[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Instance members are the case under test; MethodStep resolves an instance for them.")]
internal sealed class Target
{
	public static Task<string> StaticAsync(string value) => Task.FromResult($"static:{value}");

	public Task<string> ConcatAsync(string first, int second) => Task.FromResult($"{first}:{second}");

	public Task<string> WithContextAsync(StepRunContext context, string value) => Task.FromResult($"{context.Instance.InstanceId}:{value}");

	public Task<string> WithTokenAsync(string value, CancellationToken cancellationToken) => Task.FromResult($"{value}:{cancellationToken.IsCancellationRequested}");

	public Task<string> WithOptionalAsync(string first, string second = "fallback") => Task.FromResult($"{first}:{second}");

	public Task<string> NoArgumentsAsync() => Task.FromResult("nothing to do");

	public Task<string> GenericAsync<T>(T first, EmbeddedPayload second) => Task.FromResult($"{typeof(T).FullName}|{first}|{second.Value}");

	public List<string> GenericNoResultCalls { get; } = [];

	public Task GenericNoResultAsync<T>(T first, EmbeddedPayload second)
	{
		GenericNoResultCalls.Add($"{typeof(T).FullName}|{first}|{second.Value}");
		return Task.CompletedTask;
	}

	public Task NoResultAsync(string value) => Task.CompletedTask;

	public string Synchronous() => "sync";

	public Task<string> ThrowsAsync() => Task.FromException<string>(new InvalidTimeZoneException("from inside the step"));

	public Task<string> ThrowsSynchronously() => throw new InvalidTimeZoneException("thrown before any task existed");

	public async Task<string> ThrowsAfterAwaitAsync()
	{
		// Yields first, so the returned task is genuinely incomplete when the reflective awaiter inspects it.
		await Task.Yield();
		throw new InvalidTimeZoneException("thrown after yielding");
	}
}

/// <summary>The shape the <c>GenericInvocationArray</c> golden's embedded raw-JSON argument deserializes into.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Constructed by the deserializer while binding the golden's embedded payload to a step parameter.")]
internal sealed record EmbeddedPayload
{
	[JsonPropertyName("embedded")]
	public string? Value { get; init; }

	[JsonPropertyName("nested")]
	public EmbeddedNesting? Nested { get; init; }
}

/// <summary>The golden's inner object, modelled so the embedded payload is deserialized in full rather than partly ignored.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Constructed by the deserializer while binding the golden's embedded payload to a step parameter.")]
internal sealed record EmbeddedNesting
{
	[JsonPropertyName("n")]
	public int N { get; init; }
}
