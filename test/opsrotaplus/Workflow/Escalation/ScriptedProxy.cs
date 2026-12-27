// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Fakes the scripted methods of a large interface, records every call by method name and refuses all the others.
/// </summary>
[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy derives from it at run time.")]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates it.")]
internal class ScriptedProxy : DispatchProxy
{
	private Dictionary<string, Func<object?[], object?>> _methods = [];

	public List<(string Method, object?[] Arguments)> Calls { get; } = [];

	/// <summary>Creates a fake of an interface.</summary>
	/// <typeparam name="T">The interface.</typeparam>
	/// <param name="methods">What each scripted method answers, by method name.</param>
	/// <param name="script">The object that holds the calls made to the fake.</param>
	/// <returns>The fake.</returns>
	public static T Create<T>(Dictionary<string, Func<object?[], object?>> methods, out ScriptedProxy script)
		where T : class
	{
		T proxy = Create<T, ScriptedProxy>();
		script = (ScriptedProxy)(object)proxy;
		script._methods = methods;
		return proxy;
	}

	/// <inheritdoc/>
	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
	{
		string name = targetMethod!.Name;

		// A step may call the fake from several sends at once.
		lock (Calls)
		{
			Calls.Add((name, args ?? []));
		}

		return _methods.TryGetValue(name, out Func<object?[], object?>? method) ? method(args ?? []) : throw new NotSupportedException(name);
	}
}
