// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Reflection;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// One call a fake received, with the audit actor that was set while it ran.
/// </summary>
internal sealed record FakeCall(string Name, IReadOnlyList<object?> Arguments, string? Actor);

/// <summary>
/// A stand-in for a store interface. It records every call and answers with what <see cref="Returns"/> set up, else
/// with nothing: <see langword="null"/>, <see langword="false"/> or an empty list.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "DispatchProxy derives a type from it.")]
public class Fake<T> : DispatchProxy
	where T : class
{
	private readonly Dictionary<string, Func<object?[], object?>> _answers = new(StringComparer.Ordinal);

	private readonly ConcurrentQueue<FakeCall> _calls = new();

	/// <summary>Gets the fake as the interface.</summary>
	public T Instance => (T)(object)this;

	internal IReadOnlyList<FakeCall> Calls => [.. _calls];

	internal static Fake<T> New() => (Fake<T>)(object)Create<T, Fake<T>>();

	/// <summary>Sets the value the member answers with; an exception thrown by the function is thrown by the member.</summary>
	internal Fake<T> Returns(string member, Func<object?[], object?> answer)
	{
		_answers[member] = answer;
		return this;
	}

	internal Fake<T> Returns(string member, object? value) => Returns(member, _ => value);

	/// <inheritdoc/>
	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
	{
		ArgumentNullException.ThrowIfNull(targetMethod);
		object?[] arguments = args ?? [];
		_calls.Enqueue(new FakeCall(targetMethod.Name, arguments, OpsRotaPlusAuditActor.Current));

		Type result = targetMethod.ReturnType.GetGenericArguments()[0];
		object? value = _answers.TryGetValue(targetMethod.Name, out Func<object?[], object?>? answer) ? answer(arguments) : Nothing(result);

		return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(result).Invoke(null, [value]);
	}

	private static object? Nothing(Type type)
	{
		if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
		{
			return Array.CreateInstance(type.GetGenericArguments()[0], 0);
		}

		return type.IsValueType ? Activator.CreateInstance(type) : null;
	}
}
