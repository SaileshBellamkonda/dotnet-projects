// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Fakes one method of a large interface and refuses all the others.
/// </summary>
[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy derives from it at run time.")]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates it.")]
internal class SingleMethodProxy : DispatchProxy
{
	private string _method = string.Empty;
	private Func<object?[], object?> _answer = _ => null;

	/// <summary>
	/// Creates a fake of an interface.
	/// </summary>
	/// <typeparam name="T">The interface.</typeparam>
	/// <param name="method">The name of the method that the fake answers, or an empty string for none.</param>
	/// <param name="answer">Gets the arguments of a call and returns its result.</param>
	/// <returns>The fake.</returns>
	public static T Create<T>(string method, Func<object?[], object?> answer)
		where T : class
	{
		T proxy = Create<T, SingleMethodProxy>();
		SingleMethodProxy fake = (SingleMethodProxy)(object)proxy;
		fake._method = method;
		fake._answer = answer;
		return proxy;
	}

	/// <inheritdoc/>
	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		=> targetMethod?.Name == _method ? _answer(args ?? []) : throw new NotSupportedException(targetMethod?.Name);
}
